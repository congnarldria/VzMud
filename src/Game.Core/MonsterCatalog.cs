namespace Game.Core
{
    /// <summary>怪物模板。實際數值由伺服器複製到格子上，客戶端不能指定。</summary>
    public static class MonsterCatalog
    {
        public static MonsterSpawn Goblin(int depth)
        {
            return new MonsterSpawn
            {
                TemplateId = "goblin",
                Name = "哥布林",
                Hp = 12 + depth,
                MaxHp = 12 + depth,
                Atk = 5 + depth / 2,
                Def = 1,
                Spd = 5,
                MoveRange = 2,
                AttackRange = 1,
                Depth = depth
            };
        }

        public static MonsterSpawn Slime(int depth)
        {
            return new MonsterSpawn
            {
                TemplateId = "slime",
                Name = "史萊姆",
                Hp = 10 + depth,
                MaxHp = 10 + depth,
                Atk = 4,
                Def = 2,
                Spd = 3,
                MoveRange = 2,
                AttackRange = 1,
                Depth = depth
            };
        }

        public static MonsterSpawn Skeleton(int depth)
        {
            return new MonsterSpawn
            {
                TemplateId = "skeleton",
                Name = "骷髏兵",
                Hp = 16 + depth * 2,
                MaxHp = 16 + depth * 2,
                Atk = 7 + depth / 2,
                Def = 3,
                Spd = 4,
                MoveRange = 2,
                AttackRange = 1,
                Depth = depth
            };
        }

        public static MonsterSpawn FromGlyph(char glyph, int depth)
        {
            switch (glyph)
            {
                case 'G': return Goblin(depth);
                case 'L': return Slime(depth);
                case 'M': return Skeleton(depth);
                default: return Goblin(depth);
            }
        }
    }
}
