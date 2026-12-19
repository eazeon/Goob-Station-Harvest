// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Harvest.CCVar;

namespace Content.Server.NPC.Pathfinding;

public sealed partial class PathfindingSystem
{
    private void InitializeHarvest()
    {
        Subs.CVar(_cfg, HarvestCVars.PathfindingTickBudgetMs, ms => PathTime = TimeSpan.FromMilliseconds(ms), true);
    }
}
