using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;
using Kiln.Resources;

namespace Kiln.Host.Hosting;

/// <summary>
/// The contract a game implements to be run by <see cref="KilnHost"/> (§12, KR-03, KR-27).
/// </summary>
/// <remarks>
/// <para>
/// Members are listed in call order (D068). The host calls each exactly once per run, on the
/// calling thread, before any engine thread starts; <see cref="OnShutdown"/> runs on the same
/// thread after the simulation has stopped.
/// </para>
/// <para>
/// <see cref="OnStart"/> comes before <see cref="ConfigureSystems"/> so that the services a game
/// creates there already exist when it hands them to the systems that drive them. A game keeps
/// its services however it likes; the engine never stores, enumerates or calls them.
/// </para>
/// <para>
/// An interface rather than a base class, for the same reason as <see cref="ISystem"/>: members
/// a game leaves empty are default interface members, and the game keeps its inheritance slot.
/// </para>
/// </remarks>
public interface IGame
{
    GameManifest Manifest { get; }

    /// <summary>Registers the resource provider and decoders (§3). Placeholder until step 2.</summary>
    void ConfigureResources(IResourceRegistry resources) { }

    /// <summary>Registers component types (§4).</summary>
    void ConfigureWorld(World world) { }

    /// <summary>The world exists and is configured. Create services here.</summary>
    void OnStart(GameContext context);

    /// <summary>
    /// Builds and registers systems, by phase. Constructors do their setup (D012). The system set
    /// is fixed when this returns.
    /// </summary>
    void ConfigureSystems(ISystemRegistry systems);

    /// <summary>After the last step. Dispose services here.</summary>
    void OnShutdown() { }
}
