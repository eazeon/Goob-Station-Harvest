// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.IntegrationTests.Pair;
using Content.Server._Harvest.AndroidNpc.Components;
using Content.Server.Chat.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.NPC.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Pinpointer;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using static Content.IntegrationTests.Tests._Harvest.AndroidNpc.AndroidRealRoundTests;

namespace Content.IntegrationTests.Tests._Harvest.AndroidNpc;

/// <summary>
/// Not a test: follows every android of a real round on Saltern for several game minutes, with some mess, customers
/// and an injured crew member, and writes what each one does, says and where it goes, plus every popup a player
/// would see, to <c>android_observation.log</c> in the test work directory.
/// </summary>
[TestFixture]
public sealed class AndroidObservationTests
{
    [Test]
    [Explicit]
    public async Task ObserveARealRound()
    {
        const int minutes = 12;
        var pair = await AndroidTestPool.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true, Map = "Saltern" });
        var server = pair.Server;
        var client = pair.Client;
        var sEnt = server.EntMan;
        var xforms = sEnt.System<SharedTransformSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var popups = new List<(string Text, NetCoordinates Where)>();
        var seenLabels = new Dictionary<Content.Client.Popups.PopupSystem.WorldPopupLabel, int>();
        var said = new Dictionary<EntityUid, List<string>>();
        var log = new StringBuilder();
        var beacons = new List<(Vector2 Position, string Name)>();
        var humans = new Dictionary<string, EntityUid>();

        await server.WaitRunTicks(300);

        string Time() => $"{(int) timing.CurTime.TotalMinutes:00}:{timing.CurTime.Seconds:00}";
        string Name(EntityUid uid) => sEnt.TryGetComponent<MetaDataComponent>(uid, out var meta) ? meta.EntityName : uid.ToString();
        string Room(EntityUid uid)
        {
            var position = xforms.GetWorldPosition(uid);
            var (beaconPos, name) = beacons.MinBy(b => (b.Position - position).LengthSquared());
            return $"{name} ({(beaconPos - position).Length():0}m)";
        }

        EntityUid Human(string name, string beacon)
        {
            var human = sEnt.SpawnEntity("MobHuman", FreeTileNear(sEnt, beacon));
            sEnt.System<MetaDataSystem>().SetEntityName(human, name);
            humans[name] = human;
            return human;
        }

        // A crew member walks up to the android before talking to it, as a player would.
        void SayTo(string human, AndroidJob job, string message)
        {
            var android = FindAndroid(sEnt, job);
            xforms.SetCoordinates(humans[human], xforms.GetMoverCoordinates(android).Offset(new Vector2(0.6f, 0f)));
            Say(human, message);
        }

        void Say(string human, string message)
        {
            log.AppendLine($"{Time()} [scenario] {human}: {message}");
            sEnt.System<ChatSystem>().TrySendInGameICMessage(humans[human], message, InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        }

        string FirstName(AndroidJob job) => sEnt.GetComponent<AndroidIdentityComponent>(FindAndroid(sEnt, job)).FirstName;

        await server.WaitAssertion(() =>
        {
            var query = sEnt.AllEntityQueryEnumerator<NavMapBeaconComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var beacon, out var xform))
            {
                if (xform.GridUid != null)
                    beacons.Add((xforms.GetWorldPosition(xform), beacon.Text ?? Name(uid)));
            }

            // A player observing from the bar, with a range covering the whole station, sees every popup.
            cfg.SetCVar(CVars.NetMaxUpdateRange, 150f);
            var observer = sEnt.SpawnEntity("MobObserver", FreeTileNear(sEnt, "DefaultStationBeaconBar"));
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.Sessions.Single(), observer, true);

            // Some mess around the station.
            var puddles = sEnt.System<PuddleSystem>();
            foreach (var beacon in new[] { "DefaultStationBeaconBar", "DefaultStationBeaconMedbay", "DefaultStationBeaconArrivals", "DefaultStationBeaconLibrary" })
            {
                puddles.TrySpillAt(FreeTileNear(sEnt, beacon), new Solution("Blood", 20), out _);
                sEnt.SpawnEntity("FoodPacketChipsTrash", FreeTileNear(sEnt, beacon));
            }

            sEnt.SpawnEntity("TrashBananaPeel", FreeTileNear(sEnt, "DefaultStationBeaconService"));
            Human("Martin Dupont", "DefaultStationBeaconBar");
            Human("Julie Morel", "DefaultStationBeaconKitchen");
            Human("Paul Girard", "DefaultStationBeaconLibrary");

            foreach (var android in AllAndroids())
                sEnt.GetComponent<AndroidComponent>(android).Trace = new List<string>();

            log.AppendLine($"{Time()} androids: {string.Join(", ", AllAndroids().Select(a => $"{Name(a)} [{sEnt.GetComponent<AndroidComponent>(a).Job}] in {Room(a)}"))}");
        });

        var scenario = new Dictionary<int, Action>
        {
            [20] = () => SayTo("Martin Dupont", AndroidJob.Bartender, $"Bonjour {FirstName(AndroidJob.Bartender)}, une bière s'il te plaît"),
            [40] = () => SayTo("Julie Morel", AndroidJob.Cook, $"{FirstName(AndroidJob.Cook)}, je voudrais un burger s'il te plaît"),
            [90] = () =>
            {
                var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
                sEnt.System<DamageableSystem>().TryChangeDamage(humans["Paul Girard"], new DamageSpecifier(blunt, 45), true, canMiss: false);
                log.AppendLine($"{Time()} [scenario] Paul Girard takes 45 blunt in the library");
            },
            [95] = () =>
            {
                // On the radio, as a player far away would call.
                var text = $"{FirstName(AndroidJob.Paramedic)}, soigne-moi, je suis à la bibliothèque";
                log.AppendLine($"{Time()} [scenario] Paul Girard (radio): {text}");
                var caller = humans["Paul Girard"];
                var chat = new ChatMessage(ChatChannel.Radio, text, string.Empty, sEnt.GetNetEntity(caller), null);
                var ev = new Content.Server.Radio.RadioReceiveEvent(caller, server.ProtoMan.Index<Content.Shared.Radio.RadioChannelPrototype>("Common"), chat, chat,
                    server.ProtoMan.Index<Content.Shared._EinsteinEngines.Language.LanguagePrototype>("TauCetiBasic"), caller);
                sEnt.EventBus.RaiseLocalEvent(FindAndroid(sEnt, AndroidJob.Paramedic), ref ev);
            },
            [150] = () => SayTo("Martin Dupont", AndroidJob.Janitor, $"{FirstName(AndroidJob.Janitor)}, suis-moi"),
            [200] = () => Say("Martin Dupont", $"{FirstName(AndroidJob.Janitor)}, retourne au travail"),
            [240] = () => SayTo("Martin Dupont", AndroidJob.Bartender, $"{FirstName(AndroidJob.Bartender)}, tu fais quoi ?"),
            [300] = () =>
            {
                Human("Lea Fontaine", "DefaultStationBeaconChapel");
                AndroidParamedicTests.WearSensors(server, humans["Lea Fontaine"]);
                var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
                sEnt.System<DamageableSystem>().TryChangeDamage(humans["Lea Fontaine"], new DamageSpecifier(blunt, 110), true, canMiss: false);
                log.AppendLine($"{Time()} [scenario] Lea Fontaine falls critical in the chapel");
            },
            [420] = () => Say("Julie Morel", "Androïdes, comment ça va ?"),
            [480] = () =>
            {
                sEnt.System<PuddleSystem>().TrySpillAt(FreeTileNear(sEnt, "DefaultStationBeaconKitchen"), new Solution("Vomit", 30), out _);
                log.AppendLine($"{Time()} [scenario] vomit in the kitchen");
            },
        };

        var last = new Dictionary<EntityUid, string>();
        var still = new Dictionary<EntityUid, (Vector2 Position, int Seconds)>();
        for (var second = 1; second <= minutes * 60; second++)
        {
            await pair.RunTicksSync(30);

            // Popups shown to the observing player, new ones or repeated ones.
            await client.WaitPost(() =>
            {
                foreach (var label in client.System<Content.Client.Popups.PopupSystem>().WorldLabels)
                {
                    if (seenLabels.TryGetValue(label, out var repeats) && repeats == label.Repeats)
                        continue;
                    seenLabels[label] = label.Repeats;
                    popups.Add((label.Text, client.EntMan.GetNetCoordinates(label.InitialPos)));
                }
            });

            await server.WaitAssertion(() =>
            {
                if (scenario.TryGetValue(second, out var step))
                    step();

                foreach (var (text, where) in popups)
                {
                    var position = xforms.ToMapCoordinates(sEnt.GetCoordinates(where)).Position;
                    var near = AllAndroids().Concat(humans.Values).MinBy(a => (xforms.GetWorldPosition(a) - position).LengthSquared());
                    log.AppendLine($"{Time()} POPUP near {Name(near)} ({(xforms.GetWorldPosition(near) - position).Length():0.0}m): {text}");
                }
                popups.Clear();

                foreach (var android in AllAndroids())
                {
                    var lines = sEnt.GetComponent<AndroidComponent>(android).RecentLines;
                    var previous = said.GetValueOrDefault(android) ?? new List<string>();
                    var overlap = Enumerable.Range(0, previous.Count + 1)
                        .First(skip => previous.Skip(skip).SequenceEqual(lines.Take(previous.Count - skip)));
                    foreach (var line in lines.Skip(previous.Count - overlap))
                        log.AppendLine($"{Time()} SAY {Name(android)}: {line}");
                    said[android] = lines.ToList();
                }

                foreach (var android in AllAndroids())
                {
                    var comp = sEnt.GetComponent<AndroidComponent>(android);
                    var branch = string.Join(" > ", (comp.Trace ?? new List<string>())
                        .Where(t => !t.EndsWith(": Failure"))
                        .Select(t => t.Trim().Split(':')[0]));
                    var order = sEnt.TryGetComponent<AndroidOrderComponent>(android, out var o) ? $" order={o.OrderType}" : "";
                    var steering = sEnt.TryGetComponent<NPCSteeringComponent>(android, out var s) ? $" steer={s.Status}" : "";
                    var held = sEnt.System<SharedHandsSystem>().GetActiveItem(android) is { } item ? $" holds={Name(item)}" : "";
                    var patient = sEnt.TryGetComponent<AndroidMedicComponent>(android, out var medic) && medic.Patient is { } p
                        ? $" patient={Name(p)}/{sEnt.GetComponent<Content.Shared.Mobs.Components.MobStateComponent>(p).CurrentState}" +
                          $"/{sEnt.GetComponent<DamageableComponent>(p).TotalDamage}dmg/{(xforms.GetWorldPosition(p) - xforms.GetWorldPosition(android)).Length():0.0}m" +
                          $"/{sEnt.GetComponent<MetaDataComponent>(p).EntityPrototype?.ID} in {Room(p)}"
                        : "";
                    var state = $"{comp.Status}{(comp.BreakState != AndroidBreakState.None ? $"/{comp.BreakState}" : "")}{order} in {Room(android)} [{branch}]{steering}{held}{patient} dmg={sEnt.GetComponent<DamageableComponent>(android).TotalDamage}";
                    if (!last.TryGetValue(android, out var previous) || previous != state)
                        log.AppendLine($"{Time()} {Name(android)} [{comp.Job}] {state}");
                    last[android] = state;

                    var position = xforms.GetWorldPosition(android);
                    var (from, seconds) = still.GetValueOrDefault(android, (position, 0));
                    seconds = (position - from).Length() < 0.3f ? seconds + 1 : 0;
                    still[android] = (seconds == 0 ? position : from, seconds);
                    if (seconds == 15 && s is { Status: SteeringStatus.Moving })
                        log.AppendLine($"{Time()} STUCK {Name(android)} has not moved for 15 s while steering to {s.Coordinates}");
                }
            });
        }

        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, "android_observation.log");
        await File.WriteAllTextAsync(path, log.ToString());
        TestContext.WriteLine($"Observation written to {path}");
        await pair.CleanReturnAsync();

        List<EntityUid> AllAndroids()
        {
            var result = new List<EntityUid>();
            var query = sEnt.AllEntityQueryEnumerator<AndroidComponent>();
            while (query.MoveNext(out var uid, out _))
                result.Add(uid);
            return result;
        }
    }
}
