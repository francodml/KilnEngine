using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Kiln.Render.Commands
{
	public readonly record struct ClearRenderCommand(Vector4 Color) : IRenderCommand;
}
