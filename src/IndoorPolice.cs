using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace LivingInteriors
{
    public sealed class Officer
    {
        public Ped Ped;
        public Spot Target;
        public int Next, Since;
        public bool Fighting, Leaving;
    }

    // Police inside buildings: an entry team that has to reach the door, stack up and go in, then clears the
    // rooms one by one weapons up. Witnesses point the way. Tactical Pursuit decides whether an officer sees you.
    public sealed partial class InteriorsScript
    {
        private readonly List<Officer> team = new List<Officer>();
        private readonly List<Ped> perimeter = new List<Ped>();
        private int teamDueAt, teamStars, nextWitnessAt, searchDoneAt;
        private int[] order;
        private bool hasTip;
        private Vector3 tipPos;
        private Npc witness;

        private void Police(Ped me, int now)
        {
            Survey s = survey;
            if (s.Spots.Count < 3) return;
            int stars = Game.Player.Wanted.WantedLevel;
            int phase = PursuitPhase();
            if (stars == 0)
            {
                if (team.Count > 0) Withdraw(s, now, "end of alert");
                teamDueAt = 0; hasTip = false; order = null;
                UpdateTeam(s, me, now, phase);
                return;
            }
            bool contact = phase == 1 || phase == -1;
            bool searching = phase == 2 || phase == 3;
            Vector3 lkp;
            bool lkpHere = PursuitLkp(out lkp) && (Flat(lkp, s.Door) < 45f || Nearest(s, lkp) != null);
            bool sawEntry = s.Template ? door != null && door.PoliceSaw : true;
            bool knowHere = contact && sawEntry || searching && (lkpHere || s.Template && door != null && door.PoliceSaw) || hasTip;

            if (knowHere && !s.TeamSent && teamDueAt == 0 && maxOfficers > 0)
            {
                float dist = s.Template && door != null ? door.CopDist : NearestCopDist(me, 150f);
                teamDueAt = now + InteriorRules.EntryDelayMs(dist, stars, rng.NextDouble());
                teamStars = stars;
                Log("TEAM due in " + (teamDueAt - now) / 1000 + "s stars=" + stars + " phase=" + phase + " copDist=" + dist.ToString("0", Inv));
            }
            if (teamDueAt != 0 && now >= teamDueAt)
            {
                teamDueAt = 0;
                s.TeamSent = true;
                SpawnTeam(s, me, Math.Max(stars, teamStars), now);
            }
            UpdateTeam(s, me, now, phase);
            if (witnessesOn) WitnessTick(s, me, now);
        }

        private float NearestCopDist(Ped me, float radius)
        {
            float best = 120f;
            foreach (Ped c in World.GetNearbyPeds(me, radius))
            {
                if (c == null || !c.Exists() || c.IsDead || !IsCop(c)) continue;
                float d = c.Position.DistanceTo(me.Position);
                if (d < best) best = d;
            }
            return best;
        }

        private int CopsInside(Survey s, Ped me)
        {
            int n = 0;
            foreach (Ped c in World.GetNearbyPeds(me, 50f))
                if (c != null && c.Exists() && !c.IsDead && IsCop(c) && InteriorOf(c) == s.Interior) n++;
            return n;
        }

        // =================================================================== entry team
        private void SpawnTeam(Survey s, Ped me, int stars, int now)
        {
            int n = Math.Min(maxOfficers, InteriorRules.EntryTeam(stars));
            if (n <= 0) return;
            if (!s.Template && CopsInside(s, me) >= 2) { Log("TEAM not needed: officers already inside"); return; }
            bool swat = InteriorRules.Swat(stars);
            Vector3 at = s.Door;
            float face = HeadingTo(at, s.Hall);
            Vector3 right = new Vector3((float)Math.Cos(face * Math.PI / 180.0), (float)Math.Sin(face * Math.PI / 180.0), 0f);
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = at + right * ((i % 2 == 0 ? 1f : -1f) * (.6f + .5f * (i / 2)));
                Ped p = CreateCop(swat, i, pos, face);
                if (p == null) continue;
                Officer o = new Officer();
                o.Ped = p; o.Since = now; o.Next = now;
                team.Add(o);
            }
            if (team.Count == 0) return;
            order = null;
            BuildOrder(s);
            searchDoneAt = 0;
            GTA.UI.Screen.ShowSubtitle("~b~" + (swat ? "SWAT" : "Police") + "~s~ : \"POLICE! Nobody move!\"", 4000);
            // Customers freeze, get down or raise their hands; staff watch.
            foreach (Npc c in npcs)
            {
                if (c.State == NpcState.Leaving || c.State == NpcState.Witness || c.Ped == null || !c.Ped.Exists()) continue;
                if (c.Ped.Position.DistanceTo(at) > 25f) continue;
                double u = rng.NextDouble();
                if (InteriorRules.IsStaff(c.Role) || u > .8) { Function.Call(Hash.TASK_LOOK_AT_ENTITY, c.Ped, team[0].Ped, 8000, 0, 2); continue; }
                if (c.Spot != null && c.Spot.Owner == c) c.Spot.Owner = null;
                c.Spot = null; c.State = NpcState.Panicked; c.Until = now + 20000;
                c.Ped.Task.ClearAllImmediately();
                if (u < .5) c.Ped.Task.Cower(20000); else c.Ped.Task.HandsUp(12000);
            }
            Log("TEAM in " + s.Name + " officers=" + team.Count + (swat ? " SWAT" : ""));
        }

        private Ped CreateCop(bool swat, int i, Vector3 pos, float heading)
        {
            string model = swat ? "s_m_y_swat_01" : (rng.NextDouble() < .25 ? "s_f_y_cop_01" : "s_m_y_cop_01");
            Model m = new Model(model);
            if (!m.IsInCdImage || !m.Request(1000)) return null;
            Ped p = Ped.Create(m, pos, heading);
            m.MarkAsNoLongerNeeded();
            if (p == null) return null;
            p.IsPersistent = true;
            Function.Call(Hash.SET_PED_AS_COP, p, true);
            Function.Call(Hash.SET_PED_RELATIONSHIP_GROUP_HASH, p, new Model("COP").Hash);
            Function.Call(Hash.SET_PED_KEEP_TASK, p, true);
            WeaponHash w = swat ? WeaponHash.CarbineRifle : (i == 1 ? WeaponHash.PumpShotgun : WeaponHash.Pistol);
            p.Weapons.Give(w, 300, true, true);
            if (!swat) p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
            p.Armor = swat ? 100 : 50;
            p.Accuracy = swat ? 45 : 28;
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p, 46, true);
            return p;
        }

        // Clearing order: from the door inward, or from where a witness pointed.
        private void BuildOrder(Survey s)
        {
            List<int> idx = new List<int>();
            for (int i = 0; i < s.Spots.Count; i++) if (!s.Spots[i].Chair) idx.Add(i);
            float[] dDoor = new float[idx.Count], dTip = new float[idx.Count];
            for (int k = 0; k < idx.Count; k++)
            {
                Spot sp = s.Spots[idx[k]];
                dDoor[k] = sp.DistDoor;
                dTip[k] = hasTip ? Flat(sp.Pos, tipPos) : 0f;
            }
            int[] o = InteriorRules.SearchOrder(dDoor, dTip, hasTip);
            order = new int[o.Length];
            for (int k = 0; k < o.Length; k++) order[k] = idx[o[k]];
        }

        private void UpdateTeam(Survey s, Ped me, int now, int phase)
        {
            bool fight = phase == 1 || phase == -1 && Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, Game.Player) == false && Game.Player.Wanted.WantedLevel > 0;
            for (int i = team.Count - 1; i >= 0; i--)
            {
                Officer o = team[i];
                Ped p = o.Ped;
                if (p == null || !p.Exists() || p.IsDead) { if (p != null && p.Exists()) p.MarkAsNoLongerNeeded(); team.RemoveAt(i); continue; }
                if (o.Leaving)
                {
                    if (s != null && Flat(p.Position, s.Door) < 2.5f && !p.IsOnScreen || now - o.Next > 40000 && !p.IsOnScreen) { p.Delete(); team.RemoveAt(i); }
                    continue;
                }
                if (Game.Player.Wanted.WantedLevel == 0) continue;
                if (fight)
                {
                    if (!o.Fighting) { Function.Call(Hash.TASK_COMBAT_PED, p, me, 0, 16); o.Fighting = true; }
                    continue;
                }
                o.Fighting = false;
                if (s == null || order == null) continue;
                bool reached = o.Target != null && Flat(p.Position, o.Target.Pos) < 1.8f;
                if (reached) o.Target.Cleared = true;
                if (o.Target == null || reached || now > o.Next)
                {
                    o.Target = NextUncleared(s, o);
                    if (o.Target == null)
                    {
                        if (searchDoneAt == 0) searchDoneAt = now;
                        continue;
                    }
                    Vector3 t = o.Target.Pos, aim = t + new Vector3(0f, 0f, 1f);
                    // Weapon up, walking, slicing each room from the doorway.
                    Function.Call(Hash.TASK_GO_TO_COORD_WHILE_AIMING_AT_COORD, p, t.X, t.Y, t.Z, aim.X, aim.Y, aim.Z, 1f, false, .5f, 4f, true, 0, false, FullAuto);
                    o.Next = now + 15000;
                }
            }
            // Everything cleared and nobody found: the team reports and leaves.
            if (s != null && searchDoneAt != 0 && now - searchDoneAt > 8000 && team.Count > 0 && !fight)
                Withdraw(s, now, "area searched, nothing found");
        }

        private Spot NextUncleared(Survey s, Officer me)
        {
            foreach (int i in order)
            {
                Spot sp = s.Spots[i];
                if (sp.Cleared) continue;
                bool taken = false;
                foreach (Officer o in team) if (o != me && o.Target == sp) { taken = true; break; }
                if (!taken) return sp;
            }
            return null;
        }

        private void Withdraw(Survey s, int now, string why)
        {
            bool any = false;
            foreach (Officer o in team)
            {
                if (o.Leaving || o.Ped == null || !o.Ped.Exists()) continue;
                o.Leaving = true; o.Next = now; any = true;
                o.Ped.Task.ClearAll();
                if (s != null) Walk(o.Ped, s.Door, 1f); else o.Ped.MarkAsNoLongerNeeded();
            }
            if (any)
            {
                GTA.UI.Screen.ShowSubtitle("~b~Radio~s~ : \"" + Capital(why) + ".\"", 3500);
                Log("TEAM withdraw: " + why);
            }
            searchDoneAt = 0;
        }

        private static string Capital(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        private void ReleaseTeam(bool hard)
        {
            foreach (Officer o in team)
            {
                if (o.Ped == null || !o.Ped.Exists()) continue;
                if (hard || !o.Ped.IsOnScreen) o.Ped.Delete(); else o.Ped.MarkAsNoLongerNeeded();
            }
            team.Clear();
            teamDueAt = 0; order = null; hasTip = false; witness = null; searchDoneAt = 0;
        }

        // =================================================================== witnesses
        private Ped NearestOfficer(Ped from, float radius)
        {
            Ped best = null; float bd = radius;
            foreach (Officer o in team)
            {
                if (o.Leaving || o.Ped == null || !o.Ped.Exists() || o.Ped.IsDead) continue;
                float d = o.Ped.Position.DistanceTo(from.Position);
                if (d < bd) { bd = d; best = o.Ped; }
            }
            if (best != null) return best;
            foreach (Ped c in World.GetNearbyPeds(from, radius))
                if (c != null && c.Exists() && !c.IsDead && IsCop(c) && survey != null && InteriorOf(c) == survey.Interior) return c;
            return null;
        }

        private void WitnessTick(Survey s, Ped me, int now)
        {
            if (witness != null || now < nextWitnessAt) return;
            nextWitnessAt = now + 8000;
            Npc pick = null;
            foreach (Npc n in npcs)
            {
                if (n.Ped == null || !n.Ped.Exists() || n.Ped.IsDead || n.SeenAt == 0 || now - n.SeenAt > 90000) continue;
                if (n.State == NpcState.Leaving || n.State == NpcState.Witness || n.Panic == Panic.Flee) continue;
                if (NearestOfficer(n.Ped, 35f) == null) continue;
                if (!InteriorRules.WitnessTalks(n.Role, n.Fled, rng.NextDouble())) { n.SeenAt = 0; continue; }   // he will not talk
                pick = n; break;
            }
            if (pick == null) return;
            Ped cop = NearestOfficer(pick.Ped, 35f);
            if (pick.Spot != null && pick.Spot.Owner == pick) pick.Spot.Owner = null;
            pick.Spot = null;
            pick.State = NpcState.Witness; pick.Step = 0; pick.NextStep = now + 25000;
            pick.Ped.Task.ClearAll();
            Function.Call(Hash.REQUEST_ANIM_DICT, pick.Female ? "gestures@f@standing@casual" : "gestures@m@standing@casual");
            Function.Call(Hash.TASK_GO_TO_ENTITY, pick.Ped, cop, -1, 1.8f, 1f, 0f, 0);
            witness = pick;
        }

        private void WitnessStep(Survey s, Npc n, Ped me, int now)
        {
            Ped cop = NearestOfficer(n.Ped, 40f);
            if (cop == null || now > n.NextStep) { if (witness == n) witness = null; Leave(s, n, now); return; }
            if (n.Step == 0 && n.Ped.Position.DistanceTo(cop.Position) < 2.8f)
            {
                Vector3 t = n.SeenPos;
                Function.Call(Hash.TASK_TURN_PED_TO_FACE_COORD, n.Ped, t.X, t.Y, t.Z, 1500);
                string dict = n.Female ? "gestures@f@standing@casual" : "gestures@m@standing@casual";
                if (Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict))
                    Function.Call(Hash.TASK_PLAY_ANIM, n.Ped, dict, "gesture_point", 4f, -4f, 2500, 48, 0f, false, false, false);
                Spot where = Nearest(s, t);
                string said = where != null && where.Kitchen ? "He went toward the kitchen!"
                    : where != null && where.Back ? "He went through the back, over there!"
                    : lastCover > .3f ? "He blended into the crowd, over there!" : "He was right here a minute ago!";
                GTA.UI.Screen.ShowSubtitle(RoleName(n.Role) + " : \"" + said + "\"", 4000);
                Say(n.Ped, "GENERIC_HI");
                hasTip = true; tipPos = t;
                PublishTip(t, now);
                BuildOrder(s);
                foreach (Officer o in team) o.Target = null;
                foreach (Spot sp in s.Spots) if (Flat(sp.Pos, t) < 12f) sp.Cleared = false;
                searchDoneAt = 0;
                n.Step = 1; n.NextStep = now + 5000;
                Log("WITNESS " + RoleName(n.Role) + " points to " + Fmt(t));
            }
            else if (n.Step == 1 && now > n.NextStep - 1500)
            {
                if (witness == n) witness = null;
                Leave(s, n, now);
            }
        }

        // =================================================================== outside the door
        private void SpawnPerimeter(Vector3 exit, float awayHeading, int count, int stars)
        {
            double a = awayHeading * Math.PI / 180.0;
            Vector3 fwd = new Vector3(-(float)Math.Sin(a), (float)Math.Cos(a), 0f), right = new Vector3(fwd.Y, -fwd.X, 0f);
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = exit + fwd * (5f + 1.5f * i) + right * (i % 2 == 0 ? 3f : -3f);
                Vector3 g = SafeCoord(pos, false, 0);
                if (g != Vector3.Zero && Flat(g, pos) < 5f) pos = g;
                Ped p = CreateCop(InteriorRules.Swat(stars), i, pos, (awayHeading + 180f) % 360f);
                if (p == null) continue;
                Function.Call(Hash.TASK_AIM_GUN_AT_COORD, p, exit.X, exit.Y, exit.Z + 1f, 20000, false, false);
                perimeter.Add(p);
            }
            if (perimeter.Count > 0) Log("PERIMETER " + perimeter.Count + " officers at the exit");
        }

        private void PoliceOutside(Ped me, int now)
        {
            if (perimeter.Count == 0) return;
            bool over = Game.Player.Wanted.WantedLevel == 0;
            for (int i = perimeter.Count - 1; i >= 0; i--)
            {
                Ped p = perimeter[i];
                if (p == null || !p.Exists()) { perimeter.RemoveAt(i); continue; }
                if (p.IsDead || over || p.Position.DistanceTo(me.Position) > 150f) { p.MarkAsNoLongerNeeded(); perimeter.RemoveAt(i); }
            }
        }

        private void ReleasePerimeter(bool hard)
        {
            foreach (Ped p in perimeter) if (p != null && p.Exists()) { if (hard) p.Delete(); else p.MarkAsNoLongerNeeded(); }
            perimeter.Clear();
        }
    }
}
