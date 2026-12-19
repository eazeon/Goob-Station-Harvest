// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Harvest.AndroidNpc.Components;

namespace Content.Server.Popups;

public sealed partial class PopupSystem
{
    /// <summary>
    /// A single-message predicted popup is the actor's own feedback ("You activate the cleanade."), which the server
    /// shows to everyone else because a player's client already showed it to them. An android has no client: its
    /// feedback would only reach onlookers, worded as if they had acted.
    /// </summary>
    private bool IsAndroid(EntityUid? recipient)
    {
        return recipient != null && HasComp<AndroidComponent>(recipient.Value);
    }
}
