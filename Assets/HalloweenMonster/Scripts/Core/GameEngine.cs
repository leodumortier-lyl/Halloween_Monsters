using System;
using System.Collections.Generic;
using System.Linq;

namespace HalloweenMonster.Core
{
    public enum Phase { Transfer, Choosing, Results, GameOver }

    class PoisonEffect { public int OwnerId; public MonsterState Monster; public int PlayerId = -1; }
    class DynamiteEffect { public int OwnerId; public Target Target; public int RoundPlaced; }

    public class FinalScore
    {
        public PlayerState Player;
        public float Score;
        public int RewardPieces;
        public bool Winner;
    }

    /// <summary>Moteur du jeu, indépendant de Unity.</summary>
    public class GameEngine
    {
        public readonly GameConfig Config;
        public readonly List<PlayerState> Players = new List<PlayerState>();
        public MonsterState[] Battlefield;
        public readonly List<MonsterState> Queue = new List<MonsterState>();
        public readonly List<int> TurnOrder = new List<int>();   // ids, index 0 = position 1
        public int Round { get; private set; }
        public Phase Phase { get; private set; }

        /// <summary>Annonces publiques du dernier round (seuls les noms des tueurs sont révélés).</summary>
        public readonly List<string> PublicLog = new List<string>();
        /// <summary>Journal complet et secret (révélé en fin de partie).</summary>
        public readonly List<string> SecretLog = new List<string>();
        public List<FinalScore> FinalScores;

        readonly Random rng;
        readonly Dictionary<int, PlayerAction> actions = new Dictionary<int, PlayerAction>();
        readonly List<PoisonEffect> poisons = new List<PoisonEffect>();
        readonly List<DynamiteEffect> dynamites = new List<DynamiteEffect>();
        List<int> previousOrder = new List<int>();

        public GameEngine(GameConfig config, IList<(string name, bool bot, int alliance)> players)
        {
            Config = config;
            rng = config.Seed >= 0 ? new Random(config.Seed) : new Random();
            for (int i = 0; i < players.Count; i++)
            {
                Players.Add(new PlayerState
                {
                    Id = i,
                    Name = players[i].name,
                    IsBot = players[i].bot,
                    AllianceId = players[i].alliance,
                    Pieces = config.StartingPieces,
                });
            }
            ValidateAlliances();
            SetupMonsters();
            Round = 0;
            StartNextRound();
        }

        void ValidateAlliances()
        {
            foreach (var grp in Players.Where(p => p.AllianceId >= 0).GroupBy(p => p.AllianceId))
            {
                var members = grp.ToList();
                if (members.Count == 1) members[0].AllianceId = -1; // une alliance d'un seul joueur n'a pas de sens
                if (members.Count > Config.MaxAllianceSize)
                    throw new ArgumentException("Une alliance ne peut pas dépasser " + Config.MaxAllianceSize + " joueurs.");
            }
        }

        void SetupMonsters()
        {
            // Disposition fixe, comme dans l'épisode : les premiers sur le champ, la suite dans la file.
            var all = MonsterRoster.Create().Select(d => new MonsterState(d)).ToList();
            Battlefield = new MonsterState[Config.BattlefieldSize];
            for (int i = 0; i < Battlefield.Length; i++) Battlefield[i] = all[i];
            Queue.AddRange(all.Skip(Battlefield.Length));
        }

        // ---------- Utilitaires ----------
        public PlayerState Get(int id) { return Players[id]; }
        public int AliveCount() { return Players.Count(p => p.Alive); }
        public IEnumerable<PlayerState> Alive() { return Players.Where(p => p.Alive); }

        public PlayerState PlayerAtPosition(int position)
        {
            if (position < 1 || position > TurnOrder.Count) return null;
            return Players[TurnOrder[position - 1]];
        }

        public void Public(string msg) { PublicLog.Add(msg); SecretLog.Add("[R" + Round + "] " + msg); }
        public void Secret(string msg) { SecretLog.Add("[R" + Round + "] " + msg); }

        public bool MonstersRemaining()
        {
            return Battlefield.Any(m => m != null) || Queue.Count > 0;
        }

        public List<PlayerState> AllianceMembers(int allianceId)
        {
            return Players.Where(p => p.AllianceId == allianceId && p.Alive).ToList();
        }

        // ---------- Déroulement ----------
        void StartNextRound()
        {
            Round++;
            actions.Clear();
            PublicLog.Clear();
            ComputeBaseOrder();
            Phase = Phase.Transfer;
        }

        /// <summary>Ordre : PV décroissants. Égalité : tirage au sort au 1er round, puis ordre inversé par rapport au round précédent.</summary>
        public void ComputeBaseOrder()
        {
            var alive = Alive().ToList();
            var tiebreak = alive.ToDictionary(p => p.Id, p => rng.Next());
            alive.Sort((a, b) =>
            {
                int c = b.VP.CompareTo(a.VP);
                if (c != 0) return c;
                int ia = previousOrder.IndexOf(a.Id), ib = previousOrder.IndexOf(b.Id);
                if (ia >= 0 && ib >= 0) return ib.CompareTo(ia);
                return tiebreak[a.Id].CompareTo(tiebreak[b.Id]);
            });
            TurnOrder.Clear();
            TurnOrder.AddRange(alive.Select(p => p.Id));
            for (int i = 0; i < TurnOrder.Count; i++) Players[TurnOrder[i]].OrderPosition = i + 1;
        }

        /// <summary>Transfert de PV entre membres d'une même alliance (chacun doit garder au moins 1 PV).</summary>
        public string TransferVP(int fromId, int toId, int amount)
        {
            if (Phase != Phase.Transfer) return "Les transferts ne sont possibles qu'en début de round.";
            var from = Get(fromId); var to = Get(toId);
            if (fromId == toId || amount <= 0) return "Transfert invalide.";
            if (!from.Alive || !to.Alive) return "Joueur éliminé.";
            if (from.AllianceId < 0 || from.AllianceId != to.AllianceId) return "Les transferts se font uniquement au sein d'une alliance.";
            if (from.VP - amount < 1) return "Il faut garder au moins 1 PV.";
            from.VP -= amount; to.VP += amount;
            Secret(from.Name + " transfère " + amount + " PV à " + to.Name + ".");
            ComputeBaseOrder();
            return null;
        }

        public void EndTransferPhase()
        {
            if (Phase != Phase.Transfer) return;
            ComputeBaseOrder();
            Phase = Phase.Choosing;
            foreach (var bot in Alive().Where(p => p.IsBot))
                SubmitAction(BotBrain.Decide(this, bot, rng));
        }

        /// <summary>Scouter : 1 Piece, montre les PV restants des monstres sur le champ.</summary>
        public int[] BuyScouter(int playerId)
        {
            var p = Get(playerId);
            if (p.Pieces < 1) return null;
            p.Pieces--;
            Secret(p.Name + " achète un Scouter.");
            return Battlefield.Select(m => m == null ? -1 : m.Hp).ToArray();
        }

        public bool HasSubmitted(int playerId) { return actions.ContainsKey(playerId); }

        public bool AllSubmitted() { return Alive().All(p => actions.ContainsKey(p.Id)); }

        public string SubmitAction(PlayerAction a)
        {
            if (Phase != Phase.Choosing) return "Ce n'est pas le moment de choisir.";
            var p = Get(a.PlayerId);
            if (!p.Alive) return "Joueur éliminé.";
            if (p.CountOf(a.Weapon) < 1) return "Tu n'as pas cette arme.";
            if (a.UseOrderChange && p.Pieces < 1) return "Il faut 1 Piece pour changer d'ordre.";
            if (a.SecondTarget.HasValue && (a.Weapon != WeaponType.DualSwords || a.SecondTarget.Value.Same(a.Target)))
                a.SecondTarget = null;
            actions[a.PlayerId] = a;
            return null;
        }

        /// <summary>Résout toutes les attaques dans l'ordre du tour.</summary>
        public void Resolve()
        {
            if (Phase != Phase.Choosing || !AllSubmitted()) return;

            // 1. Changements d'ordre (1 Piece chacun), appliqués dans l'ordre de base.
            foreach (var id in TurnOrder.ToList())
            {
                var a = actions[id];
                if (!a.UseOrderChange) continue;
                var p = Get(id);
                if (p.Pieces < 1) continue;
                p.Pieces--;
                TurnOrder.Remove(id);
                int idx = Math.Max(0, Math.Min(TurnOrder.Count, a.DesiredPosition - 1));
                TurnOrder.Insert(idx, id);
                Secret(p.Name + " change d'ordre vers la position " + (idx + 1) + ".");
            }
            for (int i = 0; i < TurnOrder.Count; i++) Players[TurnOrder[i]].OrderPosition = i + 1;
            Secret("Ordre effectif : " + string.Join(", ", TurnOrder.Select((id, i) => (i + 1) + "." + Players[id].Name)));

            // 2. Attaques.
            foreach (var id in TurnOrder.ToList())
            {
                var p = Get(id);
                if (!p.Alive) continue;
                StartOfTurnEffects(p);
                if (!p.Alive) continue;
                Execute(p, actions[id]);
            }

            // 3. Effets dont le propriétaire a été éliminé : ils agissent en fin de round, sans récompense.
            foreach (var d in dynamites.Where(d => !Get(d.OwnerId).Alive && d.RoundPlaced < Round).ToList())
            {
                dynamites.Remove(d);
                Hit(null, d.Target, WeaponInfo.Damage(WeaponType.Dynamite), WeaponType.Dynamite);
            }
            foreach (var po in poisons.Where(x => !Get(x.OwnerId).Alive).ToList())
                TickPoison(po, null);

            previousOrder = TurnOrder.ToList();
            if (PublicLog.Count == 0) Public("Aucun monstre n'a été vaincu ce round.");

            if (!MonstersRemaining() || Round >= Config.MaxRounds || AliveCount() <= 1)
                FinishGame();
            else
                Phase = Phase.Results;
        }

        public void NextRound()
        {
            if (Phase == Phase.Results) StartNextRound();
        }

        void StartOfTurnEffects(PlayerState p)
        {
            // Le gel posé par ce joueur prend fin à son tour.
            foreach (var m in Battlefield) if (m != null && m.FrozenBy == p.Id) m.FrozenBy = -1;
            // Dynamite posée au round précédent.
            foreach (var d in dynamites.Where(d => d.OwnerId == p.Id && d.RoundPlaced < Round).ToList())
            {
                dynamites.Remove(d);
                Secret("La dynamite de " + p.Name + " explose sur " + d.Target.Label() + ".");
                Hit(p, d.Target, WeaponInfo.Damage(WeaponType.Dynamite), WeaponType.Dynamite);
            }
            // Poison.
            foreach (var po in poisons.Where(x => x.OwnerId == p.Id).ToList())
                TickPoison(po, p);
        }

        void TickPoison(PoisonEffect po, PlayerState owner)
        {
            if (po.Monster != null)
            {
                int slot = Array.IndexOf(Battlefield, po.Monster);
                if (slot < 0 || po.Monster.Hp <= 0) { poisons.Remove(po); return; }
                Secret("Le poison ronge " + po.Monster.Def.Name + ".");
                DamageMonster(owner, slot, 1, WeaponType.Poison, isTick: true);
                if (po.Monster.Hp <= 0) poisons.Remove(po);
            }
            else
            {
                var victim = Get(po.PlayerId);
                if (!victim.Alive || owner == null) { poisons.Remove(po); return; }
                if (victim.OrderPosition >= 1) HiddenRule.ApplyDamage(this, owner, victim.OrderPosition, 1, WeaponType.Dagger);
                if (!victim.Alive) poisons.Remove(po);
            }
        }

        internal void AddPoisonOnPlayer(int ownerId, int victimId)
        {
            poisons.Add(new PoisonEffect { OwnerId = ownerId, PlayerId = victimId });
        }

        void Execute(PlayerState p, PlayerAction a)
        {
            if (a.Weapon != WeaponType.Dagger) p.Specials.Remove(a.Weapon);
            switch (a.Weapon)
            {
                case WeaponType.Dynamite:
                    dynamites.Add(new DynamiteEffect { OwnerId = p.Id, Target = a.Target, RoundPlaced = Round });
                    Secret(p.Name + " pose une dynamite sur " + a.Target.Label() + ".");
                    break;
                case WeaponType.DualSwords:
                    if (a.SecondTarget.HasValue)
                    {
                        Hit(p, a.Target, 2, a.Weapon);
                        Hit(p, a.SecondTarget.Value, 2, a.Weapon);
                    }
                    else Hit(p, a.Target, 4, a.Weapon);
                    break;
                default:
                    Hit(p, a.Target, WeaponInfo.Damage(a.Weapon), a.Weapon);
                    break;
            }
        }

        void Hit(PlayerState attacker, Target t, int damage, WeaponType weapon)
        {
            if (t.Kind == TargetKind.Field) DamageMonster(attacker, t.Index, damage, weapon, false);
            else if (attacker != null) HiddenRule.ApplyDamage(this, attacker, t.Index, damage, weapon);
        }

        void DamageMonster(PlayerState attacker, int slot, int damage, WeaponType weapon, bool isTick)
        {
            string who = attacker == null ? "Un effet orphelin" : attacker.Name;
            if (slot < 0 || slot >= Battlefield.Length) return;
            var m = Battlefield[slot];
            if (m == null) { Secret(who + " frappe le champ " + (slot + 1) + " : il est vide."); return; }
            if (m.FrozenBy >= 0 && (attacker == null || m.FrozenBy != attacker.Id))
            {
                Secret(who + " attaque " + m.Def.Name + " (" + WeaponInfo.Name(weapon) + ") mais il est gelé : aucun effet.");
                return;
            }
            int dealt = Math.Min(damage, m.Hp); // l'excédent est perdu
            m.Hp -= dealt;
            if (!isTick) Secret(who + " frappe " + m.Def.Name + " (champ " + (slot + 1) + ") avec " + WeaponInfo.Name(weapon) + " : -" + dealt + ", reste " + m.Hp + ".");

            if (m.Hp <= 0) { KillMonster(attacker, slot); return; }

            if (!isTick && attacker != null)
            {
                if (weapon == WeaponType.Ice) m.FrozenBy = attacker.Id;
                if (weapon == WeaponType.Poison) poisons.Add(new PoisonEffect { OwnerId = attacker.Id, Monster = m });
            }
        }

        void KillMonster(PlayerState killer, int slot)
        {
            var m = Battlefield[slot];
            poisons.RemoveAll(x => x.Monster == m);
            if (killer != null)
            {
                killer.VP += m.Def.Hp;
                killer.Pieces += m.Def.LootPieces;
                killer.Specials.AddRange(m.Def.LootWeapons);
                Public(killer.Name + " a vaincu " + m.Def.Name + " (+" + m.Def.Hp + " PV, butin : " + m.Def.LootLabel() + ").");
            }
            else Public(m.Def.Name + " a succombé sans vainqueur.");

            if (Queue.Count > 0)
            {
                Battlefield[slot] = Queue[0];
                Queue.RemoveAt(0);
                Secret(Battlefield[slot].Def.Name + " entre sur le champ " + (slot + 1) + ".");
            }
            else Battlefield[slot] = null;
        }

        void FinishGame()
        {
            Phase = Phase.GameOver;
            FinalScores = new List<FinalScore>();
            foreach (var p in Players)
            {
                float score = p.VP;
                if (p.Alive && p.AllianceId >= 0)
                {
                    var mates = AllianceMembers(p.AllianceId);
                    score = (float)mates.Average(x => x.VP); // score moyen de l'alliance
                }
                FinalScores.Add(new FinalScore { Player = p, Score = p.Alive ? score : -1 });
            }
            float best = FinalScores.Max(s => s.Score);
            var winners = FinalScores.Where(s => s.Score == best && s.Player.Alive).ToList();
            int share = winners.Count > 0 ? Config.WinnerPieces / winners.Count : 0;
            foreach (var w in winners) { w.Winner = true; w.RewardPieces = share; w.Player.Pieces += share; }
            FinalScores = FinalScores.OrderByDescending(s => s.Score).ThenByDescending(s => s.Player.Pieces).ToList();
            Public("Fin de la partie !");
        }

        public List<string> PublicSummaryHeader()
        {
            return new List<string> { "Round " + Round + " / " + Config.MaxRounds };
        }
    }
}
