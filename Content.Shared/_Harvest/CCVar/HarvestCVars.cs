// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Shared._Harvest.CCVar;

[CVarDefs]
public sealed class HarvestCVars
{
    /// <summary>
    /// Milliseconds of path searching per tick; unfinished searches go on the next tick. Integration tests raise
    /// it so a path takes the same number of ticks whatever the load of the machine.
    /// </summary>
    public static readonly CVarDef<float> PathfindingTickBudgetMs =
        CVarDef.Create("harvest.pathfinding_tick_budget_ms", 3f, CVar.SERVERONLY);
}
