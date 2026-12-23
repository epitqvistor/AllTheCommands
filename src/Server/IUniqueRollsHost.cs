using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server;

/// <summary>
/// The unique roll editor's game side (UniqueRollsGatewayHost.cs, compiled against the live Gateway): a unique's
/// modifiers with their roll ranges, and the unique made with chosen values into the player's inventory.
/// </summary>
public interface IUniqueRollsHost
{
    /// <param name="ownValues">The player may type values out of the game's ranges (<see cref="OwnValues"/>).</param>
    RollsResponse Describe(string connectionId, RollsRequest request, bool ownValues);

    Task<RollsBuildResponse> BuildAsync(string connectionId, RollsBuildRequest request, bool ownValues, CancellationToken cancellationToken);
}
