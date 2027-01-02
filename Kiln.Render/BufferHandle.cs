using Kiln.Core.Identity;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace Kiln.Render
{
	public readonly record struct BufferHandle(Slot Slot)
	{
		public bool IsNone => Slot.IsNone;
	};
}
