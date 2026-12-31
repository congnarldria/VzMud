namespace Game.Core
{
    /// <summary>Monster templates. The server copies stats onto tiles; clients cannot choose them.</summary>
    public static class MonsterCatalog
    {
        public static MonsterSpawn Goblin(int depth)
        {
            return new MonsterSpawn
            {
                TemplateId = "goblin",
                Name = "Goblin",
                Hp = 12 + depth,
                MaxHp = 12 + depth,
                Atk = 5 + depth / 2,
                Def = 1,
                Spd = 5,
                MoveRange = 2,
                AttackRange = 1,
                Depth = depth,
                Aggressive = true
            };
        }

        public static MonsterSpawn Slime(int depth)
        {
            return new MonsterSpawn
            {
                TemplateId = "slime",
                Name = "Slime",
                Hp = 10 + depth,
                MaxHp = 10 + depth,
                Atk = 4,
                Def = 2,
                Spd = 3,
                MoveRange = 2,
                AttackRange = 1,
                Depth = depth,
                Aggressive = true
            };
        }

        public static MonsterSpawn Skeleton(int depth)
        {
            return new MonsterSpawn
            {
                TemplateId = "skeleton",
                Name = "Skeleton",
                Hp = 16 + depth * 2,
                MaxHp = 16 + depth * 2,
                Atk = 7 + depth / 2,
                Def = 3,
                Spd = 4,
                MoveRange = 2,
                AttackRange = 1,
                Depth = depth,
                Aggressive = true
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
