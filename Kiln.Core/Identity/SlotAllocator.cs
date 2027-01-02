namespace Kiln.Core.Identity
{
	public sealed class SlotAllocator
	{
		private const int DefaultCapacity = 32;
		private uint _nextUnused;

		private byte[] _generation;
		readonly Stack<uint> _free;
		public SlotAllocator(int initialCapacity)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
			_generation = new byte[initialCapacity];
			_free = new();
		}
		public SlotAllocator() : this(DefaultCapacity) { }

		private void EnsureCapacity(uint index) {
			int size  = _generation.Length;
			while (index >= (uint)size)
				size *= 2;

			Array.Resize(ref _generation, size);
		}

		public Slot Allocate() {
			uint index = _free.Count > 0 ? _free.Pop() : _nextUnused++;
			EnsureCapacity(index);

			// If generation = 0, we're initialising a fresh index
			if (_generation[index] == 0)
				_generation[index] = 1;

			return new Slot(index, _generation[index]);
		}

		public void Free(Slot slot) {
			var index = slot.Index;

			if (!IsValid(slot))
				throw new InvalidOperationException($"Attempt to free a stale slot: {slot} does not match current generation.");

			// Wrap around to first gen
			// After 255 generations if we're using gen 1 there's something else wrong.
			int nextgen = _generation[index] + 1;
			if (nextgen > byte.MaxValue)
				nextgen = 1;

			_generation[index] = (byte)nextgen;
			_free.Push(index);
		}

		public bool IsValid(Slot slot)
		{
			if (slot.Index >= _nextUnused || slot.IsNone)
				return false;
			return slot.Generation == _generation[slot.Index];
		}
	}
}
