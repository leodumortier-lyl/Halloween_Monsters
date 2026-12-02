using System.Collections.Generic;

namespace HalloweenMonster.Core
{
    public enum WeaponType { Dagger, Poison, Ice, DualSwords, Grenade, Dynamite }

    public static class WeaponInfo
    {
        public static string Name(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.Dagger: return "Dague";
                case WeaponType.Poison: return "Poison";
                case WeaponType.Ice: return "Glace";
                case WeaponType.DualSwords: return "Doubles épées";
                case WeaponType.Grenade: return "Grenade";
                case WeaponType.Dynamite: return "Dynamite";
            }
            return w.ToString();
        }

        public static int Damage(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.Dagger: return 3;
                case WeaponType.Poison: return 1;
                case WeaponType.Ice: return 3;
                case WeaponType.DualSwords: return 4;
                case WeaponType.Grenade: return 6;
                case WeaponType.Dynamite: return 10;
            }
            return 0;
        }

        public static string Description(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.Dagger: return "Arme de base, 3 dégâts. Réutilisable à chaque round.";
                case WeaponType.Poison: return "1 dégât, puis 1 dégât à chacun de tes tours suivants jusqu'à la mort de la cible.";
                case WeaponType.Ice: return "3 dégâts. Gèle la cible : personne d'autre ne peut la blesser jusqu'à ton prochain tour.";
                case WeaponType.DualSwords: return "4 dégâts sur une cible, ou 2 + 2 sur deux cibles différentes.";
                case WeaponType.Grenade: return "6 dégâts immédiats.";
                case WeaponType.Dynamite: return "10 dégâts, mais explose seulement à ton tour du round suivant.";
            }
            return "";
        }
    }

    /// <summary>Définition d'un monstre. Son HP = les points de victoire qu'il rapporte.</summary>
    public class MonsterDef
    {
        public string Name;
        public string Art;      // nom de l'image dans Resources/HalloweenMonster/Art
        public int Hp;
        public int LootPieces;
        public List<WeaponType> LootWeapons = new List<WeaponType>();
        public bool Invented;   // valeurs non vues dans l'épisode

        public MonsterDef(string name, string art, int hp, int pieces, params WeaponType[] weapons)
        {
            Name = name; Art = art; Hp = hp; LootPieces = pieces;
            LootWeapons.AddRange(weapons);
        }

        public string LootLabel()
        {
            var parts = new List<string>();
            foreach (var w in LootWeapons) parts.Add(WeaponInfo.Name(w));
            if (LootPieces > 0) parts.Add(LootPieces + (LootPieces > 1 ? " Pieces" : " Piece"));
            return parts.Count == 0 ? "—" : string.Join(" + ", parts);
        }
    }

    public static class MonsterRoster
    {
        // Ordre et valeurs de l'épisode (champ de bataille puis file d'attente, de gauche à droite).
        // Les deux derniers (Fantôme, Faucheuse) sont cités dans l'épisode mais leurs valeurs sont estimées.
        public static List<MonsterDef> Create()
        {
            return new List<MonsterDef>
            {
                new MonsterDef("Monstre-arbre", "tree", 9, 0, WeaponType.Grenade, WeaponType.DualSwords),
                new MonsterDef("Citrouille", "pumpkin", 5, 0, WeaponType.Poison),
                new MonsterDef("Dokkaebi", "dokkaebi", 18, 1, WeaponType.Grenade),
                new MonsterDef("Méduse", "medusa", 15, 1),
                new MonsterDef("Sorcière", "witch", 15, 1, WeaponType.Dynamite),
                new MonsterDef("Momie", "mummy", 7, 0, WeaponType.Grenade, WeaponType.Poison),
                new MonsterDef("Clown", "clown", 12, 0, WeaponType.Grenade, WeaponType.Grenade),
                new MonsterDef("Fantôme", "ghost", 10, 1, WeaponType.Ice) { Invented = true },
                new MonsterDef("Faucheuse", "reaper", 20, 2) { Invented = true },
            };
        }
    }

    public class MonsterState
    {
        public MonsterDef Def;
        public int Hp;
        public int FrozenBy = -1;
        public MonsterState(MonsterDef def) { Def = def; Hp = def.Hp; }
    }

    public class PlayerState
    {
        public int Id;
        public string Name;
        public bool IsBot;
        public int VP = 5;
        public int Pieces;
        public int AllianceId = -1;   // -1 = sans alliance
        public bool Alive = true;
        public List<WeaponType> Specials = new List<WeaponType>();
        public int OrderPosition;     // 1-based, ordre effectif du round en cours

        public int CountOf(WeaponType w)
        {
            if (w == WeaponType.Dagger) return 1;
            int n = 0;
            foreach (var s in Specials) if (s == w) n++;
            return n;
        }
    }

    public enum TargetKind { Field, Order }

    /// <summary>Une cible = un numéro de case. L'attaque ne rate jamais : elle frappe ce qui occupe la case au moment de la résolution.</summary>
    public struct Target
    {
        public TargetKind Kind;
        public int Index; // Field : 0..BattlefieldSize-1 ; Order : position 1-based

        public static Target Field(int i) { return new Target { Kind = TargetKind.Field, Index = i }; }
        public static Target Order(int pos) { return new Target { Kind = TargetKind.Order, Index = pos }; }
        public bool Same(Target o) { return Kind == o.Kind && Index == o.Index; }
        public string Label() { return Kind == TargetKind.Field ? "Champ " + (Index + 1) : "Position " + Index; }
    }

    public class PlayerAction
    {
        public int PlayerId;
        public WeaponType Weapon = WeaponType.Dagger;
        public Target Target;
        public Target? SecondTarget;      // Doubles épées en mode partagé
        public bool UseOrderChange;
        public int DesiredPosition = 1;   // 1-based
    }

    public class GameConfig
    {
        public int BattlefieldSize = 3;
        public int StartingPieces = 2;
        public int MaxRounds = 8;
        public int MaxAllianceSize = 3;
        public bool HiddenRuleEnabled = true;
        public bool BotsUseHiddenRule = false;
        public int BotSkill = 1; // 0 = facile (estimations bruitées), 1 = normal, 2 = difficile (voit les PV exacts)
        public int WinnerPieces = 6;
        public int Seed = -1;
    }
}
