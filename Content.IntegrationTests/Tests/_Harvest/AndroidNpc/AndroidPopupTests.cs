// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Harvest.AndroidNpc;

/// <summary>
/// An android's own feedback ("You activate the cleanade.") must not reach the players around it, who would read
/// it as if they had acted.
/// </summary>
[TestFixture]
public sealed class AndroidPopupTests
{
    [Test]
    public async Task OnlookersDoNotSeeTheAndroidsOwnFeedback()
    {
        var pair = await AndroidTestPool.GetServerClient(new PoolSettings { Connected = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var sEnt = server.EntMan;
        var popups = pair.Client.System<Content.Client.Popups.PopupSystem>();
        EntityUid android = default, grenade = default;

        await server.WaitAssertion(() =>
        {
            var observer = sEnt.SpawnEntity("MobObserver", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.Sessions.Single(), observer, true);
            android = sEnt.SpawnEntity("MobAndroidJanitor", map.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
            grenade = sEnt.SpawnEntity("CleanerGrenade", map.GridCoords);
            var hands = sEnt.System<SharedHandsSystem>();
            foreach (var held in hands.EnumerateHeld(android).ToList())
                sEnt.DeleteEntity(held);
            Assert.That(hands.TryPickupAnyHand(android, grenade), Is.True);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
            Assert.That(sEnt.System<SharedInteractionSystem>().UseInHandInteraction(android, grenade), Is.True));
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
            Assert.That(popups.WorldLabels.Select(l => l.Text), Has.None.Contains("activ"), "\"You activate the cleanade\" was shown to an onlooker"));

        await server.WaitAssertion(() => sEnt.DeleteEntity(grenade));
        await pair.CleanReturnAsync();
    }
}
