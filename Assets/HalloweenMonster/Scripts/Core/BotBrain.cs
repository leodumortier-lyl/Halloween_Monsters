using System;
using System.Collections.Generic;
using System.Linq;

namespace HalloweenMonster.Core
{
    /// <summary>IA simple : cherche à porter le coup final, sinon affaiblit le monstre le plus fragile.</summary>
    public static class BotBrain
    {
        public static PlayerAction Decide(GameEngine g, PlayerState bot, Random rng)
        {
            var action = new PlayerAction { PlayerId = bot.Id, Weapon = WeaponType.Dagger };

            // Estimation des PV restants selon le niveau.
            var est = new List<(int slot, int hp, MonsterState m)>();
            for (int i = 0; i < g.Battlefield.Length; i++)
            {
                var m = g.Battlefield[i];
                if (m == null) continue;
                int hp = m.Hp;
                if (g.Config.BotSkill == 0) hp = Math.Max(1, m.Hp + rng.Next(-3, 4));
                else if (g.Config.BotSkill == 1) hp = Math.Max(1, m.Hp + rng.Next(-1, 2));
                est.Add((i, hp, m));
            }

            int bestDamage = bot.Specials.Count > 0 ? bot.Specials.Max(w => WeaponInfo.Damage(w)) : 0;
            int hidden = HiddenRule.BotPick(g, bot, Math.Max(3, Math.Min(bestDamage, 6)));
            if (hidden > 0)
            {
                action.Target = Target.Order(hidden);
                var w = Cheapest(bot, hiddenDamageNeeded: g.PlayerAtPosition(hidden).VP);
                action.Weapon = w ?? WeaponType.Dagger;
                return action;
            }

            if (est.Count == 0) { action.Target = Target.Field(0); return action; }

            // Les joueurs avant moi dans l'ordre vont probablement frapper aussi : on vise ce qui est « tuable ».
            var options = new List<(WeaponType w, int slot, float score)>();
            var weapons = new List<WeaponType> { WeaponType.Dagger };
            weapons.AddRange(bot.Specials.Distinct());
            foreach (var w in weapons)
            {
                if (w == WeaponType.Dynamite) continue;
                int dmg = WeaponInfo.Damage(w);
                foreach (var e in est)
                {
                    if (e.m.FrozenBy >= 0 && e.m.FrozenBy != bot.Id) continue;
                    float score;
                    if (dmg >= e.hp) score = 100 + e.m.Def.Hp * 3 + e.m.Def.LootPieces * 8 - (w == WeaponType.Dagger ? 0 : dmg * 2);
                    else score = 10 + (dmg / (float)e.hp) * 20 - (w == WeaponType.Dagger ? 0 : 30);
                    score += (float)rng.NextDouble() * 6;
                    options.Add((w, e.slot, score));
                }
            }

            // Dynamite sur un gros monstre pas encore entamé.
            if (bot.Specials.Contains(WeaponType.Dynamite))
            {
                var big = est.OrderByDescending(e => e.hp).First();
                if (big.hp >= 8) options.Add((WeaponType.Dynamite, big.slot, 90 + big.m.Def.Hp));
            }

            if (options.Count == 0) { action.Target = Target.Field(est[0].slot); return action; }
            var best = options.OrderByDescending(o => o.score).First();
            action.Weapon = best.w;
            action.Target = Target.Field(best.slot);
            return action;
        }

        static WeaponType? Cheapest(PlayerState bot, int hiddenDamageNeeded)
        {
            if (WeaponInfo.Damage(WeaponType.Dagger) >= hiddenDamageNeeded) return WeaponType.Dagger;
            return bot.Specials.Where(w => w != WeaponType.Dynamite && WeaponInfo.Damage(w) >= hiddenDamageNeeded)
                               .OrderBy(w => WeaponInfo.Damage(w)).Cast<WeaponType?>().FirstOrDefault();
        }
    }
}
