using System;
using System.IO;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class PrivateOverlayTests
    {
        private static string RepoContentDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "content");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "world.json")))
                    return candidate;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate content/ folder.");
        }

        [Fact]
        public void Public_content_contains_no_secret_flagged_files_or_keys()
        {
            var contentDir = RepoContentDir();
            var forbiddenKeys = new[] { "secretPlacements", "distributorSeed", "privateOnly", "isSecret" };
            foreach (var file in Directory.GetFiles(contentDir, "*.json", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(file);
                Assert.DoesNotContain("secret", name, StringComparison.OrdinalIgnoreCase);
                var text = File.ReadAllText(file);
                foreach (var k in forbiddenKeys)
                {
                    Assert.DoesNotContain("\"" + k + "\"", text, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        [Fact]
        public void Private_content_overlay_overrides_public_values_and_updates_hot_reload_stamp()
        {
            var pubDir = RepoContentDir();
            var privDir = Path.Combine(Path.GetTempPath(), "vzmud-priv-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(privDir);
            try
            {
                var store = new ContentFolderStore(pubDir, privDir);
                var stampBefore = store.Stamp();
                var basePack = store.Load();
                Assert.NotNull(basePack.World);

                File.WriteAllText(Path.Combine(privDir, "world.json"), "{\"chestGoldMax\": 999}");
                var stampAfter = store.Stamp();
                Assert.NotEqual(stampBefore, stampAfter);

                var overlaidPack = store.Load();
                Assert.Equal(999, overlaidPack.World.ChestGoldMax);
                Assert.True(overlaidPack.World.TileStates.Count > 0);
            }
            finally
            {
                if (Directory.Exists(privDir)) Directory.Delete(privDir, true);
            }
        }
    }
}
