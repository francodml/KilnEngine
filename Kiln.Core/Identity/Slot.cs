namespace Kiln.Core.Identity
{
	public readonly record struct Slot
	{
		private const int IndexBits = 24;
		private const uint IndexMask = (1u << IndexBits) - 1;

		private readonly uint _id;

		public Slot(uint index, byte generation)
		{
			ArgumentOutOfRangeException.ThrowIfGreaterThan(index, IndexMask);
			_id = ((uint)generation << IndexBits) | index;
		}

		public uint Index => _id & IndexMask;
		public byte Generation => (byte)(_id >> IndexBits);

		public static readonly Slot None = default;
		public bool IsNone => Generation == 0;

		public override string ToString() => IsNone ? "Slot(None)" : $"Slot(index:{Index}:gen:{Generation})";
	}
}
