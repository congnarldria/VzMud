using System.Text.Json;
using Game.Core;

namespace Game.Server
{
    public sealed class AccountRecord
    {
        public string Name { get; set; } = "";
        public string Salt { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        public Character Character { get; set; } = new Character();
    }

    /// <summary>以 JSON 檔保存帳號與角色，重新連線後進度仍在。</summary>
    public sealed class AccountStore
    {
        private readonly string _dir;
        private readonly object _sync = new object();
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public AccountStore(string dir)
        {
            _dir = dir;
            Directory.CreateDirectory(_dir);
        }

        public bool TryLoginOrRegister(string name, string password, out Character character, out string message)
        {
            character = new Character();
            message = "";
            if (!IsValidName(name))
            {
                message = Loc.T("en", "login.badName");
                return false;
            }

            if (string.IsNullOrEmpty(password) || password.Length < 4)
            {
                message = Loc.T("en", "login.badPassword");
                return false;
            }

            lock (_sync)
            {
                var path = FindAccountPath(name);
                if (path == null)
                {
                    PasswordHasher.Hash(password, out var salt, out var hash);
                    var created = Character.CreateNew(name.Trim());
                    path = PathFor(name);
                    var record = new AccountRecord
                    {
                        Name = name.Trim(),
                        Salt = salt,
                        PasswordHash = hash,
                        Character = created
                    };
                    Write(path, record);
                    character = created;
                    message = Loc.T("en", "login.created");
                    return true;
                }

                var loaded = Read(path);
                if (loaded == null || !PasswordHasher.Verify(password, loaded.Salt, loaded.PasswordHash))
                {
                    message = Loc.T("en", "login.wrongPassword");
                    return false;
                }

                character = loaded.Character ?? Character.CreateNew(loaded.Name);
                character.Name = loaded.Name;
                if (string.IsNullOrWhiteSpace(character.Lang))
                {
                    character.Lang = "en";
                }

                message = Loc.T(character.Lang, "login.ok");
                return true;
            }
        }

        /// <summary>Load or create a trusted local character without checking a password.</summary>
        public bool TryTrustedLocalLogin(string name, out Character character, out string message)
        {
            character = new Character();
            message = "";
            if (!IsValidName(name))
            {
                message = Loc.T("en", "login.badName");
                return false;
            }

            lock (_sync)
            {
                var path = FindAccountPath(name);
                if (path == null)
                {
                    PasswordHasher.Hash(Guid.NewGuid().ToString("N"), out var salt, out var hash);
                    var created = Character.CreateNew(name.Trim());
                    path = PathFor(name);
                    var record = new AccountRecord
                    {
                        Name = name.Trim(),
                        Salt = salt,
                        PasswordHash = hash,
                        Character = created
                    };
                    Write(path, record);
                    character = created;
                    message = Loc.T("en", "login.created");
                    return true;
                }

                var loaded = Read(path);
                if (loaded == null)
                {
                    message = Loc.T("en", "login.wrongPassword");
                    return false;
                }

                character = loaded.Character ?? Character.CreateNew(loaded.Name);
                character.Name = loaded.Name;
                if (string.IsNullOrWhiteSpace(character.Lang))
                {
                    character.Lang = "en";
                }

                message = Loc.T(character.Lang, "login.ok");
                return true;
            }
        }

        public void SaveCharacter(Character character)
        {
            lock (_sync)
            {
                var path = FindAccountPath(character.Name) ?? PathFor(character.Name);
                var record = File.Exists(path) ? Read(path) : null;
                if (record == null)
                {
                    return;
                }

                record.Character = character;
                Write(path, record);
            }
        }

        public static bool IsValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 16)
            {
                return false;
            }

            foreach (var ch in name)
            {
                if (char.IsControl(ch) || ch == '/' || ch == '\\' || ch == ':' || ch == '*' || ch == '?' || ch == '"' || ch == '<' || ch == '>' || ch == '|')
                {
                    return false;
                }
            }

            return true;
        }

        private string PathFor(string name)
        {
            var safe = name.Trim();
            return Path.Combine(_dir, safe + ".json");
        }

        private string? FindAccountPath(string name)
        {
            var trimmed = (name ?? "").Trim();
            if (trimmed.Length == 0 || !Directory.Exists(_dir))
            {
                return null;
            }

            var exact = PathFor(trimmed);
            if (File.Exists(exact))
            {
                return exact;
            }

            foreach (var file in Directory.GetFiles(_dir, "*.json"))
            {
                var fileName = Path.GetFileNameWithoutExtension(file);
                if (string.Equals(fileName, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return file;
                }
            }

            return null;
        }

        private static AccountRecord? Read(string path)
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AccountRecord>(json, JsonOptions);
        }

        private static void Write(string path, AccountRecord record)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(record, JsonOptions));
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }
    }
}
