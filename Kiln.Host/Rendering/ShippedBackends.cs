using Kiln.Host.Composition;
using Kiln.Host.Hosting;
using Kiln.Render.Backends;
using Kiln.Render.OpenGL;
using Silk.NET.Windowing;

namespace Kiln.Host.Rendering;

/// <summary>
/// One graphics backend the host ships, as the backend describes itself (§8, §12; D014, D071,
/// D073).
/// </summary>
/// <remarks>
/// Every value comes from the backend project: its versions, the window context it needs, how to
/// construct it. The host holds the table and calls these; it knows nothing about any API itself.
/// </remarks>
// TO DO FRANCODML @ 2026-10-12: Struct!!!???
internal sealed record ShippedBackend(
    string Name,
    int DefaultMajor, int DefaultMinor,
    int MinimumMajor, int MinimumMinor,
    Func<int, int, GraphicsAPI> WindowApi,
    Func<IWindow, bool, IRenderBackend> Create);

/// <summary>
/// The backends the host ships, by name (D014, D071, D073).
/// </summary>
/// <remarks>
/// The host references every backend it ships so it can construct one. It never calls one: the
/// backend goes to <c>RenderManager</c>. This file names windowing types, so only the window
/// presentation touches it; the composer works with <see cref="BackendSelection"/>'s names, which
/// <see cref="AssertMatches"/> keeps in step with this table.
/// </remarks>
/* 
 * TO DO FRANCODML @ 2026-10-12: IMPORTANT - Compile this list at build time as part of some form of module manifest.
 * This shouldn't be hardcoded like this. Either it gets compiled or it gets inferred at runtime through reflection.
 * Particularly this could be a Kiln.Render concern, the RenderManager knows what backends exist, the Host merely requests one.
*/
internal static class ShippedBackends
{
    static readonly ShippedBackend[] All =
    [
        new(
            // OpenGLRenderBackend.Name,
            "opengl",
            OpenGLRenderBackend.DefaultMajor, OpenGLRenderBackend.DefaultMinor,
            OpenGLRenderBackend.MinimumMajor, OpenGLRenderBackend.MinimumMinor,
            OpenGLRenderBackend.WindowApi,
            (window, vsync) => new OpenGLRenderBackend(window, vsync)),
    ];

    /// <summary>
    /// The backend a request names, and the version to create its window at: the default for
    /// 0.0, and the default (reported) for a version below the backend's minimum (D073).
    /// </summary>
    /// <exception cref="InvalidOperationException">The host does not ship the backend; a host bug, since requests come only from <see cref="BackendSelection"/>.</exception>
    public static (ShippedBackend Backend, int Major, int Minor) Resolve(RenderBackendRequest request, TextWriter report)
    {
        var backend = All.FirstOrDefault(b => string.Equals(b.Name, request.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No shipped backend is named '{request.Name}'.");

        if (request.IsDefaultVersion)
            return (backend, backend.DefaultMajor, backend.DefaultMinor);

        if ((request.Major, request.Minor).CompareTo((backend.MinimumMajor, backend.MinimumMinor)) < 0)
        {
            report.WriteLine($"kiln: render backend '{backend.Name}' needs at least {backend.MinimumMajor}.{backend.MinimumMinor}; " +
                             $"using {backend.DefaultMajor}.{backend.DefaultMinor} instead of {request.Major}.{request.Minor}");
            return (backend, backend.DefaultMajor, backend.DefaultMinor);
        }

        return (backend, request.Major, request.Minor);
    }

    /// <summary>
    /// Checks that <paramref name="names"/> and this table list the same backends, so the
    /// Silk-free name list and the windowing table cannot drift apart.
    /// </summary>
    public static void AssertMatches(IReadOnlyList<string> names)
    {
        bool same = names.Count == All.Length
            && names.All(n => All.Any(b => string.Equals(b.Name, n, StringComparison.OrdinalIgnoreCase)));
        if (!same)
            throw new InvalidOperationException(
                $"Backend names [{string.Join(", ", names)}] do not match the shipped backends [{string.Join(", ", All.Select(b => b.Name))}].");
    }
}
