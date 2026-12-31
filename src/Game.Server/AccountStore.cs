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
                message = "名稱需為 1～16 個字，且不可含路徑符號。";
                return false;
            }

            if (string.IsNullOrEmpty(password) || password.Length < 4)
            {
                message = "密碼至少 4 個字元。";
                return false;
            }

            lock (_sync)
            {
                var path = PathFor(name);
                if (!File.Exists(path))
                {
                    PasswordHasher.Hash(password, out var salt, out var hash);
                    var created = Character.CreateNew(name);
                    var record = new AccountRecord
                    {
                        Name = name,
                        Salt = salt,
                        PasswordHash = hash,
                        Character = created
                    };
                    Write(path, record);
                    character = created;
                    message = "新角色已建立。";
                    return true;
                }

                var loaded = Read(path);
                if (loaded == null || !PasswordHasher.Verify(password, loaded.Salt, loaded.PasswordHash))
                {
                    message = "密碼錯誤。";
                    return false;
                }

                character = loaded.Character ?? Character.CreateNew(name);
                character.Name = loaded.Name;
                message = "登入成功。";
                return true;
            }
        }

        public void SaveCharacter(Character character)
        {
            lock (_sync)
            {
                var path = PathFor(character.Name);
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
