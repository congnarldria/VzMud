using System.Text.Json;
using Game.Core;

namespace Game.Server
{
    public sealed class AccountRecord
    {
        public string Name { get; set; } = "";
        public string Salt { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        /// <summary>SHA-256 of the remember-me token. The raw token is never stored.</summary>
        public string WebTokenHash { get; set; } = "";
        public List<WebTokenRecord> WebTokens { get; set; } = new List<WebTokenRecord>();
        public Character Character { get; set; } = new Character();
    }

    public sealed class WebTokenRecord
    {
        public string Hash { get; set; } = "";
        public long ExpiresUnix { get; set; }
    }

    /// <summary>以 JSON 檔保存帳號與角色，重新連線後進度仍在。</summary>
    public sealed class AccountStore
    {
        private readonly string _dir;
        private readonly object _sync = new object();
        public int MinPasswordLength { get; set; } = 8;
        public int WebTokenDays { get; set; } = 30;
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

            if (string.IsNullOrEmpty(password))
            {
                message = Loc.F("en", "login.badPassword", MinPasswordLength);
                return false;
            }

            lock (_sync)
            {
                var path = FindAccountPath(name);
                if (path == null)
                {
                    if (password.Length < MinPasswordLength)
                    {
                        message = Loc.F("en", "login.badPassword", MinPasswordLength);
                        return false;
                    }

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

        public bool SetPassword(string name, string password, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            {
                message = Loc.F("en", "login.badPassword", MinPasswordLength);
                return false;
            }

            lock (_sync)
            {
                var path = FindAccountPath(name);
                var record = path == null ? null : Read(path);
                if (record == null)
                {
                    message = Loc.T("en", "login.wrongPassword");
                    return false;
                }

                PasswordHasher.Hash(password, out var salt, out var hash);
                record.Salt = salt;
                record.PasswordHash = hash;
                record.WebTokenHash = "";
                record.WebTokens = new List<WebTokenRecord>();
                Write(path!, record);
                message = Loc.T(record.Character?.Lang ?? "en", "ok.password");
                return true;
            }
        }

        public string IssueWebToken(string name)
        {
            var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            lock (_sync)
            {
                var path = FindAccountPath(name);
                var record = path == null ? null : Read(path);
                if (record == null || path == null)
                {
                    return "";
                }

                if (record.WebTokens == null)
                {
                    record.WebTokens = new List<WebTokenRecord>();
                }

                PruneTokens(record);
                record.WebTokens.Add(new WebTokenRecord
                {
                    Hash = HashToken(token),
                    ExpiresUnix = DateTimeOffset.UtcNow.AddDays(Math.Max(1, WebTokenDays)).ToUnixTimeSeconds()
                });
                if (record.WebTokens.Count > 8)
                {
                    record.WebTokens.RemoveRange(0, record.WebTokens.Count - 8);
                }

                record.WebTokenHash = "";
                Write(path, record);
            }

            return token;
        }

        public bool TryLoginByToken(string token, out Character character, out string message)
        {
            character = new Character();
            message = Loc.T("en", "login.wrongPassword");
            if (string.IsNullOrWhiteSpace(token) || token.Length < 16)
            {
                return false;
            }

            var hash = HashToken(token.Trim());
            lock (_sync)
            {
                if (!Directory.Exists(_dir))
                {
                    return false;
                }

                foreach (var file in Directory.GetFiles(_dir, "*.json"))
                {
                    var record = Read(file);
                    if (record == null || !TokenMatches(record, hash))
                    {
                        continue;
                    }

                    character = record.Character ?? Character.CreateNew(record.Name);
                    character.Name = record.Name;
                    if (string.IsNullOrWhiteSpace(character.Lang))
                    {
                        character.Lang = "en";
                    }

                    message = Loc.T(character.Lang, "login.ok");
                    return true;
                }
            }

            return false;
        }

        public string GetCredentialFingerprint(string name)
        {
            lock (_sync)
            {
                var path = FindAccountPath(name);
                if (path == null || !File.Exists(path)) return "";
                var record = Read(path);
                return record == null ? "" : record.Salt + ":" + record.PasswordHash;
            }
        }

        public void RevokeWebTokens(string name)
        {
            lock (_sync)
            {
                var path = FindAccountPath(name);
                var record = path == null ? null : Read(path);
                if (record == null || path == null)
                {
                    return;
                }

                record.WebTokenHash = "";
                record.WebTokens = new List<WebTokenRecord>();
                Write(path, record);
            }
        }

        private static bool TokenMatches(AccountRecord record, string hash)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (record.WebTokens != null)
            {
                foreach (var token in record.WebTokens)
                {
                    if (token != null && token.ExpiresUnix > now && FixedEqual(token.Hash, hash))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void PruneTokens(AccountRecord record)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            record.WebTokens.RemoveAll(t => t == null || t.ExpiresUnix <= now || string.IsNullOrWhiteSpace(t.Hash));
        }

        private static string HashToken(string token)
        {
            var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));
            return Convert.ToHexString(bytes);
        }

        private static bool FixedEqual(string left, string right)
        {
            var a = System.Text.Encoding.UTF8.GetBytes(left ?? "");
            var b = System.Text.Encoding.UTF8.GetBytes(right ?? "");
            return a.Length == b.Length && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(a, b);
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
