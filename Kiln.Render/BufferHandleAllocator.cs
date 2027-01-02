using Kiln.Core.Identity;

namespace Kiln.Render
{
	internal sealed class BufferHandleAllocator
	{
		private readonly SlotAllocator _slotAllocator = new();

		public BufferHandle Allocate()
		{
			Slot slot = _slotAllocator.Allocate();
			return new BufferHandle(slot);
		}

		public void Free(BufferHandle handle)
		{
			_slotAllocator.Free(handle.Slot);
		}
		
		public bool IsValid(BufferHandle handle) => _slotAllocator.IsValid(handle.Slot);
	
	}
}
