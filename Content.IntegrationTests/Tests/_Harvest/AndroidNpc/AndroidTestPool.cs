// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Goobstation.Common.CCVar;
using Content.IntegrationTests.Pair;
using Content.Server._Harvest.AndroidNpc.Services;
using Content.Server._Harvest.AndroidNpc.Systems;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._Harvest.AndroidNpc;

/// <summary>
/// Test pairs for android tests: the pool disables pathfinding for every test
/// (<see cref="GoobCVars.DisablePathfinding"/>), and androids need it to move.
/// The pool reverts the cvar when the pair is returned.
/// Conversations are resolved by the local rules only: an answer from the THX-01 server, or the refused
/// connection when there is none, arrives after a delay that depends on the machine's load.
/// </summary>
public static class AndroidTestPool
{
    public static async Task<TestPair> GetServerClient(PoolSettings? settings = null)
    {
        var pair = await PoolManager.GetServerClient(settings);
        await pair.Server.WaitPost(() =>
        {
            pair.Server.ResolveDependency<IConfigurationManager>().SetCVar(GoobCVars.DisablePathfinding, false);
            pair.Server.System<AndroidConversationSystem>().SetBackend(new Thx01ConversationBackend("", 4f, null));
        });
        return pair;
    }
}
