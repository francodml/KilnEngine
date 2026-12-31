using System.Globalization;

namespace Kiln.Host.Hosting;

/// <summary>
/// A game's request for one graphics backend, optionally at a specific API version (§8, §12,
/// KR-03; D014, D073).
/// </summary>
/// <remarks>
/// <para>
/// Data, with no windowing or graphics type in it (D072): a game names what it wants, and the host
/// asks the backend what that means. Each backend owns its default and minimum versions and the
/// window context it needs (D071).
/// </para>
/// <para>
/// A version of 0.0 means the backend's default. A version below the backend's minimum is
/// reported and replaced by the default. A requested backend is tried only at the version
/// requested: if the window cannot be created at it, the host moves on to the next request.
/// </para>
/// </remarks>
/// <param name="Name">The backend's name, matched case-insensitively (for example <c>"opengl"</c>).</param>
public readonly record struct RenderBackendRequest(string Name, int Major = 0, int Minor = 0)
{
    /// <summary>Whether the request leaves the version to the backend.</summary>
    public bool IsDefaultVersion => Major == 0 && Minor == 0;

    public override string ToString() => IsDefaultVersion ? Name : $"{Name}:{Major}.{Minor}";

    /// <summary>Parses <c>name</c> or <c>name:major.minor</c>, as <c>--render-backend</c> takes it.</summary>
    /// <exception cref="ArgumentException"><paramref name="text"/> is not in that form.</exception>
    public static RenderBackendRequest Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.Split(':');
        if (parts.Length == 1 && parts[0].Length > 0)
            return new RenderBackendRequest(parts[0]);

        if (parts.Length == 2 && parts[0].Length > 0)
        {
            var version = parts[1].Split('.');
            if (version.Length == 2
                && int.TryParse(version[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
                && int.TryParse(version[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
                return new RenderBackendRequest(parts[0], major, minor);
        }

        throw new ArgumentException($"A render backend is 'name' or 'name:major.minor'; got '{text}'.");
    }
}
