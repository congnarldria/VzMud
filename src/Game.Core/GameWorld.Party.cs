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
                result.Add(player.Name, "邀請誰？");
                result.Ok = false;
                return;
            }

            var target = Find(targetName.Trim());
            if (target == null || !target.Online)
            {
                result.Add(player.Name, "對方不在線上。");
                result.Ok = false;
                return;
            }

            if (string.Equals(target.Name, player.Name, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, "不能邀請自己。");
                result.Ok = false;
                return;
            }

            if (!SamePlace(player, target))
            {
                result.Add(player.Name, "只能邀請站在同一地點的冒險者。");
                result.Ok = false;
                return;
            }

            if (target.PartyId != null)
            {
                result.Add(player.Name, "對方已有隊伍。");
                result.Ok = false;
                return;
            }

            var party = EnsureParty(player);
            if (party.MemberNames.Count >= DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, "隊伍已滿（最多 4 人）。");
                result.Ok = false;
                return;
            }

            target.PendingInvitePartyId = party.Id;
            party.PendingInviteFrom = player.Name;
            result.Add(player.Name, "已邀請 " + target.Name + "。");
            result.Add(target.Name, player.Name + " 邀請你加入隊伍。輸入「接受」或「拒絕」。");
        }

        private void AcceptInvite(CommandResult result, PlayerState player)
        {
            if (player.PartyId != null)
            {
                result.Add(player.Name, "你已經在隊伍中。");
                result.Ok = false;
                return;
            }

            if (player.PendingInvitePartyId == null || !_parties.ContainsKey(player.PendingInvitePartyId))
            {
                result.Add(player.Name, "目前沒有隊伍邀請。");
                result.Ok = false;
                return;
            }

            var party = _parties[player.PendingInvitePartyId];
            var leader = Find(party.LeaderName);
            if (leader == null || !leader.Online || !SamePlace(leader, player))
            {
                player.PendingInvitePartyId = null;
                result.Add(player.Name, "邀請已失效（對方離線或不在同一地點）。");
                result.Ok = false;
                return;
            }

            if (party.MemberNames.Count >= DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, "隊伍已滿。");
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
            result.Add(player.Name, "你加入了 " + party.LeaderName + " 的隊伍。", MessageScope.Self);
            foreach (var name in party.MemberNames)
            {
                if (!string.Equals(name, player.Name, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(name, player.Name + " 加入了隊伍。");
                }
            }
        }

        private void DeclineInvite(CommandResult result, PlayerState player)
        {
            if (player.PendingInvitePartyId == null)
            {
                result.Add(player.Name, "目前沒有隊伍邀請。");
                return;
            }

            Party party;
            if (_parties.TryGetValue(player.PendingInvitePartyId, out party))
            {
                result.Add(party.LeaderName, player.Name + " 拒絕了邀請。");
            }

            player.PendingInvitePartyId = null;
            result.Add(player.Name, "你拒絕了邀請。");
        }

        private void LeaveParty(CommandResult result, PlayerState player)
        {
            if (player.PartyId == null)
            {
                result.Add(player.Name, "你沒有隊伍。");
                return;
            }

            RemoveFromParty(result, player, "離開了隊伍。");
        }

        private void ShowParty(CommandResult result, PlayerState player)
        {
            var members = PartyMembers(player);
            var lines = members.Select(m =>
                (IsLeader(m) ? "★" : "・") + m.Name + " HP " + m.Character.Hp + "/" + m.Character.MaxHp);
            result.Add(player.Name, "【隊伍】\n" + string.Join("\n", lines));
        }

        private Party EnsureParty(PlayerState player)
        {
            if (player.PartyId != null && _parties.ContainsKey(player.PartyId))
            {
                return _parties[player.PartyId];
            }

            var party = new Party { LeaderName = player.Name };
            party.MemberNames.Add(player.Name);
            _parties[party.Id] = party;
            player.PartyId = party.Id;
            return party;
        }

        private void RemoveFromParty(CommandResult result, PlayerState player, string reason)
        {
            if (player.PartyId == null || !_parties.ContainsKey(player.PartyId))
            {
                player.PartyId = null;
                return;
            }

            var party = _parties[player.PartyId];
            party.MemberNames.RemoveAll(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase));
            player.PartyId = null;
            result.Add(player.Name, "你" + reason);
            foreach (var name in party.MemberNames.ToList())
            {
                result.Add(name, player.Name + reason);
            }

            if (party.MemberNames.Count <= 1)
            {
                foreach (var name in party.MemberNames)
                {
                    var m = Find(name);
                    if (m != null)
                    {
                        m.PartyId = null;
                        result.Add(name, "隊伍已解散。");
                    }
                }

                _parties.Remove(party.Id);
                return;
            }

            if (string.Equals(party.LeaderName, player.Name, StringComparison.OrdinalIgnoreCase))
            {
                party.LeaderName = party.MemberNames[0];
                result.Add(party.LeaderName, "你成為新隊長。");
            }
        }

        private List<PlayerState> PartyMembers(PlayerState player)
        {
            var list = new List<PlayerState>();
            if (player.PartyId != null && _parties.ContainsKey(player.PartyId))
            {
                foreach (var name in _parties[player.PartyId].MemberNames)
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
            if (player.PartyId == null || !_parties.ContainsKey(player.PartyId))
            {
                return true;
            }

            return string.Equals(_parties[player.PartyId].LeaderName, player.Name, StringComparison.OrdinalIgnoreCase);
        }

        private bool CanLeadExploration(PlayerState player)
        {
            return IsLeader(player);
        }
    }
}
