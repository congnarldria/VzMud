using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void Invite(CommandResult result, PlayerState player, string targetName)
        {
            if (string.IsNullOrWhiteSpace(targetName))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.inviteWho"));
                result.Ok = false;
                return;
            }

            var match = TargetResolver.Resolve(OnlinePlayers(), TargetResolver.PlayerIds, targetName, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, match.Success ? Loc.T(Lang(player), "error.notOnline") : match.Error);
                result.Ok = false;
                return;
            }

            var target = match.Value;
            if (string.Equals(target.Name, player.Name, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.inviteSelf"));
                result.Ok = false;
                return;
            }

            if (!SamePlace(player, target))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.inviteSamePlace"));
                result.Ok = false;
                return;
            }

            if (target.PartyId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.alreadyParty"));
                result.Ok = false;
                return;
            }

            var party = EnsureParty(player);
            if (party.MemberNames.Count >= DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.partyFull"));
                result.Ok = false;
                return;
            }

            target.PendingInvitePartyId = party.Id;
            party.PendingInviteFrom = player.Name;
            result.Add(player.Name, Loc.F(Lang(player), "ok.inviteSent", target.Name));
            result.Add(target.Name, Loc.F(Lang(target), "ok.inviteRecv", player.Name));
        }

        private void AcceptInvite(CommandResult result, PlayerState player)
        {
            if (player.PartyId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.youHaveParty"));
                result.Ok = false;
                return;
            }

            if (player.PendingInvitePartyId == null || !_state.Parties.ContainsKey(player.PendingInvitePartyId))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noInvite"));
                result.Ok = false;
                return;
            }

            var party = _state.Parties[player.PendingInvitePartyId];
            var leader = Find(party.LeaderName);
            if (leader == null || !leader.Online || !SamePlace(leader, player))
            {
                player.PendingInvitePartyId = null;
                result.Add(player.Name, Loc.T(Lang(player), "error.inviteExpired"));
                result.Ok = false;
                return;
            }

            if (party.MemberNames.Count >= DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.partyFull"));
                result.Ok = false;
                return;
            }

            party.MemberNames.Add(player.Name);
            player.PartyId = party.Id;
            player.PendingInvitePartyId = null;
            player.Character.Area = leader.Character.Area;
            player.Character.TownRoom = leader.Character.TownRoom;
            player.Character.X = leader.Character.X;
            player.Character.Y = leader.Character.Y;
            player.Character.Facing = leader.Character.Facing;
            SyncMapPosition(player);
            Reveal(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.joined", party.LeaderName), MessageScope.Self);
            foreach (var name in party.MemberNames)
            {
                if (!string.Equals(name, player.Name, StringComparison.OrdinalIgnoreCase))
                {
                    var member = Find(name);
                    result.Add(name, Loc.F(member != null ? Lang(member) : "en", "ok.memberJoined", player.Name));
                }
            }
        }

        private void DeclineInvite(CommandResult result, PlayerState player)
        {
            if (player.PendingInvitePartyId == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noInvite"));
                return;
            }

            Party party;
            if (_state.Parties.TryGetValue(player.PendingInvitePartyId, out party))
            {
                var leader = Find(party.LeaderName);
                result.Add(party.LeaderName, Loc.F(leader != null ? Lang(leader) : "en", "ok.inviteDeclined", player.Name));
            }

            player.PendingInvitePartyId = null;
            result.Add(player.Name, Loc.T(Lang(player), "ok.declined"));
        }

        private void LeaveParty(CommandResult result, PlayerState player)
        {
            if (player.PartyId == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noParty"));
                return;
            }

            RemoveFromParty(result, player, false);
        }

        private void DisbandParty(CommandResult result, PlayerState player)
        {
            if (player.PartyId == null || !_state.Parties.ContainsKey(player.PartyId))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noParty"));
                result.Ok = false;
                return;
            }

            if (!IsLeader(player))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notLeaderMove"));
                result.Ok = false;
                return;
            }

            var party = _state.Parties[player.PartyId];
            foreach (var name in party.MemberNames.ToList())
            {
                var member = Find(name);
                if (member != null)
                {
                    member.PartyId = null;
                    result.Add(name, Loc.T(Lang(member), "ok.disbanded"));
                }
            }

            _state.Parties.Remove(party.Id);
        }

        private void ShowParty(CommandResult result, PlayerState player)
        {
            var members = PartyMembers(player);
            var lines = members.Select(m =>
                (IsLeader(m) ? "* " : "- ") + EntityLabel.Player(m.Name) + " HP " + m.Character.Hp + "/" + m.Character.MaxHp);
            result.Add(player.Name, Loc.T(Lang(player), "party.title") + "\n" + string.Join("\n", lines));
        }

        private Party EnsureParty(PlayerState player)
        {
            if (player.PartyId != null && _state.Parties.ContainsKey(player.PartyId))
            {
                return _state.Parties[player.PartyId];
            }

            var party = new Party { LeaderName = player.Name };
            party.MemberNames.Add(player.Name);
            _state.Parties[party.Id] = party;
            player.PartyId = party.Id;
            return party;
        }

        private void RemoveFromParty(CommandResult result, PlayerState player, bool offline)
        {
            if (player.PartyId == null || !_state.Parties.ContainsKey(player.PartyId))
            {
                player.PartyId = null;
                return;
            }

            var party = _state.Parties[player.PartyId];
            party.MemberNames.RemoveAll(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase));
            player.PartyId = null;
            if (!offline)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.leftParty"));
            }

            foreach (var name in party.MemberNames.ToList())
            {
                var member = Find(name);
                var lang = member != null ? Lang(member) : "en";
                result.Add(name, Loc.F(lang, offline ? "ok.offlineLeft" : "ok.memberLeft", player.Name));
            }

            if (party.MemberNames.Count <= 1)
            {
                foreach (var name in party.MemberNames)
                {
                    var m = Find(name);
                    if (m != null)
                    {
                        m.PartyId = null;
                        result.Add(name, Loc.T(Lang(m), "ok.disbanded"));
                    }
                }

                _state.Parties.Remove(party.Id);
                return;
            }

            if (string.Equals(party.LeaderName, player.Name, StringComparison.OrdinalIgnoreCase))
            {
                party.LeaderName = party.MemberNames[0];
                var leader = Find(party.LeaderName);
                result.Add(party.LeaderName, Loc.T(leader != null ? Lang(leader) : "en", "ok.newLeader"));
            }
        }

        private List<PlayerState> PartyMembers(PlayerState player)
        {
            var list = new List<PlayerState>();
            if (player.PartyId != null && _state.Parties.ContainsKey(player.PartyId))
            {
                foreach (var name in _state.Parties[player.PartyId].MemberNames)
                {
                    var m = Find(name);
                    if (m != null)
                    {
                        list.Add(m);
                    }
                }
            }

            if (list.Count == 0)
            {
                list.Add(player);
            }

            return list;
        }

        private bool IsLeader(PlayerState player)
        {
            if (player.PartyId == null || !_state.Parties.ContainsKey(player.PartyId))
            {
                return true;
            }

            return string.Equals(_state.Parties[player.PartyId].LeaderName, player.Name, StringComparison.OrdinalIgnoreCase);
        }

        private bool CanLeadExploration(PlayerState player)
        {
            return IsLeader(player);
        }
    }
}
