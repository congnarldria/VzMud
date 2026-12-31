using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>手操模式不自行決策，指令來自玩家輸入。</summary>
    public sealed class ManualDecisionProvider : IDecisionProvider
    {
        public ControlMode Mode
        {
            get { return ControlMode.Manual; }
        }

        public ActionCommand Decide(DecisionContext context)
        {
            return ActionCommand.Of(ActionType.Look, "look");
        }
    }

    /// <summary>Local rules with no API key: drink a potion at low HP, pick up loot, and focus the weakest foe.</summary>
    public sealed class LocalAutoDecisionProvider : IDecisionProvider
    {
        public ControlMode Mode
        {
            get { return ControlMode.LocalAuto; }
        }

        public ActionCommand Decide(DecisionContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (context.Hp * 100 < context.MaxHp * 35 && context.HasPotion)
            {
                return ActionCommand.Of(ActionType.UseItem, "use potion", "potion");
            }

            if (context.InBattle && context.Battle != null)
            {
                return DecideBattle(context);
            }

            if (context.TileHasMonsters)
            {
                return ActionCommand.Of(ActionType.Attack, "kill", "");
            }

            if (context.TileHasLoot)
            {
                return ActionCommand.Of(ActionType.Pickup, "get all", "all");
            }

            if (context.TileHasChest)
            {
                return ActionCommand.Of(ActionType.OpenChest, "open");
            }

            if (context.Area == AreaKind.Town)
            {
                if (context.TownRoom == TownRoom.DungeonGate || context.TownRoom == TownRoom.Square)
                {
                    return ActionCommand.Of(ActionType.EnterDungeon, "enter");
                }

                return ActionCommand.Of(ActionType.MoveCompass, "north");
            }

            if (!context.IsPartyLeader)
            {
                return ActionCommand.Of(ActionType.Look, "look");
            }

            if (context.VisibleExits.Count > 0)
            {
                var exit = context.VisibleExits[0];
                Direction d;
                Directions.TryParse(exit, out d);
                var cmd = ActionCommand.Of(ActionType.MoveCompass, exit);
                cmd.Compass = d;
                return cmd;
            }

            return ActionCommand.Of(ActionType.Look, "look");
        }

        private static ActionCommand DecideBattle(DecisionContext context)
        {
            var battle = context.Battle!;
            var unit = battle.FindUnit(context.BattleUnitId ?? context.PlayerName);
            if (unit == null || !unit.Alive)
            {
                return ActionCommand.Of(ActionType.Look, "look");
            }

            BattleUnit? weakest = null;
            foreach (var foe in battle.Units)
            {
                if (!foe.Alive || foe.Side == unit.Side)
                {
                    continue;
                }

                if (weakest == null || foe.Hp < weakest.Hp)
                {
                    weakest = foe;
                }
            }

            if (weakest != null)
            {
                return ActionCommand.Of(ActionType.Attack, "kill " + weakest.DisplayName, weakest.DisplayName);
            }

            return ActionCommand.Of(ActionType.Look, "look");
        }
    }

    /// <summary>
    /// AI_BYOK 介面。真正的 HTTP 呼叫放在伺服器；核心只定義契約與失敗時的降級結果。
    /// </summary>
    public interface IAiCompletionClient
    {
        bool TryComplete(string systemPrompt, string userPrompt, int timeoutMs, out string responseText, out string error);
    }

    /// <summary>缺少金鑰、逾時或錯誤時，無縫改用 LocalAuto。</summary>
    public sealed class FallbackDecisionProvider : IDecisionProvider
    {
        private readonly IDecisionProvider _primary;
        private readonly LocalAutoDecisionProvider _fallback;
        private readonly Action<string>? _onFallback;

        public FallbackDecisionProvider(IDecisionProvider primary, LocalAutoDecisionProvider fallback, Action<string>? onFallback = null)
        {
            _primary = primary;
            _fallback = fallback;
            _onFallback = onFallback;
        }

        public ControlMode Mode
        {
            get { return _primary.Mode; }
        }

        public string? LastFallbackReason { get; private set; }

        public ActionCommand Decide(DecisionContext context)
        {
            try
            {
                var cmd = _primary.Decide(context);
                if (cmd != null && cmd.Type != ActionType.Unknown)
                {
                    LastFallbackReason = null;
                    return cmd;
                }

                return Fallback(context, "AI 回傳無法解析的指令");
            }
            catch (Exception ex)
            {
                return Fallback(context, ex.Message);
            }
        }

        private ActionCommand Fallback(DecisionContext context, string reason)
        {
            LastFallbackReason = reason;
            if (_onFallback != null)
            {
                _onFallback(reason);
            }

            return _fallback.Decide(context);
        }
    }
}

