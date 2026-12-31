using Kiln.Host.Hosting;

namespace Kiln.Host.Composition;

/// <summary>
/// The graphics backends the host ships, by name, and the order to try them in (§8, §12, KR-03;
/// D014, D073).
/// </summary>
/// <remarks>
/// Names and requested versions only, never the backends themselves: the composer uses this, and
/// the headless path runs the same composer, so nothing here may name a windowing or graphics
/// type. What a version means is the backend's business; the windowed run asks it, and
/// <c>ShippedBackends</c> checks at startup that its table and <see cref="Shipped"/> agree.
/// </remarks>
internal static class BackendSelection
{
    /// <summary>Every backend the host ships, in the order tried when a game requests none.</summary>
    public static IReadOnlyList<string> Shipped { get; } = ["opengl"];

    /// <summary>
    /// The backends to try, in order:
    /// <list type="number">
    /// <item>the command-line override;</item>
    /// <item>the manifest's requests, in order;</item>
    /// <item>every shipped backend not named above, at its default version.</item>
    /// </list>
    /// A backend the host does not ship is reported to <paramref name="report"/> and skipped.
    /// Identical requests are tried once. A named backend is tried only at the version requested
    /// for it; its default is not appended behind it, because a game that asks for a version
    /// needs that version.
    /// </summary>
    public static IReadOnlyList<RenderBackendRequest> Order(
        RenderBackendRequest? overrideRequest,
        IReadOnlyList<RenderBackendRequest> requests,
        TextWriter report)
    {
        var order = new List<RenderBackendRequest>();

        void Add(RenderBackendRequest request)
        {
            var shipped = Shipped.FirstOrDefault(n => string.Equals(n, request.Name, StringComparison.OrdinalIgnoreCase));
            if (shipped is null)
            {
                report.WriteLine($"kiln: render backend '{request.Name}' is not available; falling back");
                return;
            }

            var canonical = request with { Name = shipped };
            if (!order.Contains(canonical))
                order.Add(canonical);
        }

        if (overrideRequest is { } o)
            Add(o);
        foreach (var request in requests)
            Add(request);
        foreach (var name in Shipped)
            if (!order.Any(r => r.Name == name))
                order.Add(new RenderBackendRequest(name));

        return order;
    }
}
