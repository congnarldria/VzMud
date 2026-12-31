using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void HandleButton(CommandResult result, PlayerState player, string argument)
        {
            if (player.Character.Buttons == null)
            {
                player.Character.Buttons = new List<CustomButton>();
            }

            string verb;
            string rest;
            SplitFirst(argument ?? "", out verb, out rest);
            if (string.IsNullOrWhiteSpace(verb) || string.Equals(verb, "list", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, FormatButtons(player));
                return;
            }

            if (string.Equals(verb, "add", StringComparison.OrdinalIgnoreCase))
            {
                string label;
                string command;
                SplitButtonAdd(rest, out label, out command);
                if (label.Length == 0 || command.Length == 0)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.buttonSyntax"));
                    result.Ok = false;
                    return;
                }

                if (player.Character.Buttons.Count >= 40)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.buttonFull"));
                    result.Ok = false;
                    return;
                }

                var existing = FindButton(player, label);
                if (existing != null)
                {
                    existing.Command = command;
                    result.Add(player.Name, Loc.F(Lang(player), "ok.buttonSaved", existing.Label));
                    return;
                }

                player.Character.Buttons.Add(new CustomButton
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Label = Clip(label, 24),
                    Command = Clip(command, 200),
                    Page = "Main",
                    Size = "md",
                    Order = player.Character.Buttons.Count
                });
                result.Add(player.Name, Loc.F(Lang(player), "ok.buttonSaved", label));
                return;
            }

            if (string.Equals(verb, "del", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(verb, "delete", StringComparison.OrdinalIgnoreCase))
            {
                var found = FindButton(player, rest.Trim());
                if (found == null)
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.buttonMissing", rest.Trim()));
                    result.Ok = false;
                    return;
                }

                player.Character.Buttons.Remove(found);
                result.Add(player.Name, Loc.F(Lang(player), "ok.buttonDeleted", found.Label));
                return;
            }

            if (string.Equals(verb, "export", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, JsonSerializer.Serialize(new ButtonFile { Buttons = player.Character.Buttons }));
                return;
            }

            if (string.Equals(verb, "import", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var file = JsonSerializer.Deserialize<ButtonFile>(rest, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    var list = file != null && file.Buttons != null ? file.Buttons : JsonSerializer.Deserialize<List<CustomButton>>(rest, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (list == null)
                    {
                        throw new InvalidOperationException("empty");
                    }

                    player.Character.Buttons = SanitizeButtons(list);
                    result.Add(player.Name, Loc.F(Lang(player), "ok.buttonImport", player.Character.Buttons.Count));
                }
                catch (Exception)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.buttonImport"));
                    result.Ok = false;
                }

                return;
            }

            result.Add(player.Name, Loc.T(Lang(player), "error.buttonSyntax"));
            result.Ok = false;
        }

        private string FormatButtons(PlayerState player)
        {
            if (player.Character.Buttons.Count == 0)
            {
                return Loc.T(Lang(player), "ok.buttonEmpty");
            }

            var sb = new StringBuilder();
            sb.AppendLine(Loc.T(Lang(player), "ok.buttonList"));
            for (var i = 0; i < player.Character.Buttons.Count; i++)
            {
                var button = player.Character.Buttons[i];
                sb.Append(button.Label).Append(" = ").Append(button.Command);
                if (i + 1 < player.Character.Buttons.Count)
                {
                    sb.AppendLine();
                }
            }

            return sb.ToString();
        }

        private static CustomButton? FindButton(PlayerState player, string label)
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                return null;
            }

            for (var i = 0; i < player.Character.Buttons.Count; i++)
            {
                if (string.Equals(player.Character.Buttons[i].Label, label.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return player.Character.Buttons[i];
                }
            }

            return null;
        }

        private static void SplitButtonAdd(string rest, out string label, out string command)
        {
            label = "";
            command = "";
            var text = (rest ?? "").Trim();
            if (text.Length == 0)
            {
                return;
            }

            if (text[0] == '"')
            {
                var end = text.IndexOf('"', 1);
                if (end > 1)
                {
                    label = text.Substring(1, end - 1).Trim();
                    command = text.Substring(end + 1).Trim();
                    return;
                }
            }

            SplitFirst(text, out label, out command);
        }

        private static List<CustomButton> SanitizeButtons(List<CustomButton> source)
        {
            var list = new List<CustomButton>();
            for (var i = 0; i < source.Count && list.Count < 40; i++)
            {
                var button = source[i];
                if (button == null || string.IsNullOrWhiteSpace(button.Label) || string.IsNullOrWhiteSpace(button.Command))
                {
                    continue;
                }

                list.Add(new CustomButton
                {
                    Id = string.IsNullOrWhiteSpace(button.Id) ? Guid.NewGuid().ToString("N") : button.Id,
                    Label = Clip(button.Label.Trim(), 24),
                    Command = Clip(button.Command.Trim(), 200),
                    Color = Clip(button.Color ?? "", 16),
                    Size = button.Size == "sm" || button.Size == "lg" ? button.Size : "md",
                    Page = string.IsNullOrWhiteSpace(button.Page) ? "Main" : Clip(button.Page.Trim(), 16),
                    Order = button.Order
                });
            }

            return list;
        }

        private static string Clip(string text, int max)
        {
            if (text == null)
            {
                return "";
            }

            return text.Length <= max ? text : text.Substring(0, max);
        }

        private sealed class ButtonFile
        {
            public List<CustomButton> Buttons { get; set; } = new List<CustomButton>();
        }
    }
}
