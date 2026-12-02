// ⚠️ SPOILER — Ce fichier contient la règle cachée de l'épisode « Halloween Monster ».
// Ne l'ouvre pas si tu n'as pas fini l'épisode. Tout le reste du projet peut être lu sans risque.

namespace HalloweenMonster.Core
{
    public static class HiddenRule
    {
        public const int MinAlivePlayers = 4;
        public const int ExposedPositions = 2;

        /// <summary>La position de l'ordre du tour est-elle encadrée d'une double ligne (= une cible valide) ?</summary>
        public static bool IsFramedPosition(GameEngine g, int position)
        {
            if (!g.Config.HiddenRuleEnabled) return false;
            int n = g.TurnOrder.Count;
            if (g.AliveCount() < MinAlivePlayers) return false;
            return position > n - ExposedPositions && position <= n;
        }

        /// <summary>Attaque d'une position de l'ordre du tour : frappe le joueur qui s'y trouve, ses PV servent de points de vie.</summary>
        public static void ApplyDamage(GameEngine g, PlayerState attacker, int position, int damage, WeaponType weapon)
        {
            if (!IsFramedPosition(g, position)) { g.Secret(attacker.Name + " vise la position " + position + " : rien ne se passe."); return; }
            var victim = g.PlayerAtPosition(position);
            if (victim == null || !victim.Alive) { g.Secret(attacker.Name + " frappe la position " + position + " : elle est vide."); return; }
            if (victim.Id == attacker.Id) { g.Secret(attacker.Name + " se vise lui-même : sans effet."); return; }

            int before = victim.VP;
            victim.VP -= damage;
            g.Secret(attacker.Name + " frappe " + victim.Name + " (position " + position + ") avec " + WeaponInfo.Name(weapon) + " : -" + damage + " PV.");
            if (victim.VP > 0)
            {
                if (weapon == WeaponType.Poison) g.AddPoisonOnPlayer(attacker.Id, victim.Id);
                return;
            }

            victim.VP = 0;
            victim.Alive = false;
            attacker.VP += before;
            attacker.Pieces += victim.Pieces;
            attacker.Specials.AddRange(victim.Specials);
            g.Public("† " + attacker.Name + " a éliminé " + victim.Name + " ! (+" + before + " PV, +" + victim.Pieces + " Pieces, armes récupérées)");
            victim.Pieces = 0;
            victim.Specials.Clear();
        }

        /// <summary>Décision de bot (seulement si BotsUseHiddenRule) : retourne une position à attaquer, ou -1.</summary>
        public static int BotPick(GameEngine g, PlayerState bot, int damage)
        {
            if (!g.Config.HiddenRuleEnabled || !g.Config.BotsUseHiddenRule) return -1;
            int n = g.TurnOrder.Count;
            for (int pos = n; pos > n - ExposedPositions && pos >= 1; pos--)
            {
                var p = g.PlayerAtPosition(pos);
                if (p == null || !p.Alive || p.Id == bot.Id) continue;
                if (bot.AllianceId >= 0 && p.AllianceId == bot.AllianceId) continue;
                if (p.VP <= damage) return pos;
            }
            return -1;
        }
    }
}
