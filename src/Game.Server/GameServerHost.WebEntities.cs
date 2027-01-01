using System.Text.Json;
using Game.Core;

namespace Game.Server
{
    public sealed partial class GameServerHost
    {
        private string? AnnotateForWeb(string playerName, string text, bool enabled)
        {
            return _world is IWebEntityWorld entities
                ? entities.AnnotateWebText(playerName, text, enabled)
                : null;
        }

        private async Task ExecuteWebEntityAsync(ConnectedClient client, JsonElement root, CancellationToken ct)
        {
            string Field(string key) =>
                root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? ""
                    : "";

            CommandResult result;
            lock (_worldSync)
            {
                if (client.PlayerName == null || client.Replaced || !(_world is IWebEntityWorld entities)) return;
                result = entities.ExecuteWebEntity(client.PlayerName, Field("ref"), Field("action"), Field("choice"), Field("input"));
            }
            SaveOnline();
            await DeliverAsync(result, ct);
            if (result.ExecutedCommand.Length > 0)
                EmitStructuredChatForCommand(client, result.ExecutedCommand, result);
            await BroadcastStatesAsync(ct);
        }
    }
}
