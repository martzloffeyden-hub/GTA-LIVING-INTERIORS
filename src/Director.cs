using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace LivingInteriors
{
    public enum NpcState { Arriving, Busy, Paying, Leaving, Panicked, Witness }

    public sealed class Npc
    {
        public Ped Ped;
        public Role Role;
        public Activity Act;
        public Spot Spot;
        public NpcState State;
        public Npc Partner;
        public bool Female, Fled, Talked;
        public int Until, Step, NextStep, NextTalk, SeenAt, Group, Since;
        public Vector3 SeenPos, Target;
        public Panic Panic;
    }

    public sealed class PendingCall
    {
        public Npc Caller; public int At, Stars; public Threat Threat; public string Who;
    }

    public sealed partial class InteriorsScript
    {
        private readonly List<Npc> npcs = new List<Npc>();
        private List<Role> staffWanted = new List<Role>();
        private int customerTarget, nextPlan, cursor, nextGroup = 1, nextStaffWarn;
        private int stSpawned, stCalls, stTips, stDoors;
        private float lastCover;

        // incident in progress (the worst thing you did in here recently)
        private Threat incident = Threat.None;
        private int incidentAt, lastThreatAt;
        private PendingCall pendingCall;

        private static readonly string[] DanceDicts =
        {
            "anim@amb@nightclub@mini@dance@dance_solo@male@var_a@", "anim@amb@nightclub@mini@dance@dance_solo@female@var_a@",
            "anim@amb@nightclub@mini@dance@dance_solo@male@var_b@", "anim@amb@nightclub@mini@dance@dance_solo@female@var_b@"
        };
        private static readonly string[] DanceClips = { "high_center", "high_center_up", "med_center", "high_center_down" };

        private static readonly Vector3 Up = new Vector3(0f, 0f, 1f);

        // =================================================================== director
        private void Direct(Ped me, int now)
        {
            Survey s = survey;
            if (s.Venue == Venue.Unknown || s.Spots.Count < 3) return;
            UpdateThreat(s, me, now);
            if (now >= nextPlan) Plan(s, now);
            Populate(s, me, now);
            UpdateNpcs(s, me, now);
            Greet(s, me, now);
            StaffWarn(s, me, now);
            CallTick(me, now);
        }

        private void Plan(Survey s, int now)
        {
            nextPlan = now + 5000;
            int h = Hour(), m = Minute(), d = Day();
            if (s.Venue == Venue.Residence || s.Venue == Venue.Hotel)
            {
                // Only the household of the address you walked into; an apartment you own stays yours.
                customerTarget = s.Template && door != null ? Math.Min(InteriorRules.ResidentsAwake(door.Seed, h, d), s.Capacity) : 0;
                staffWanted = s.Venue == Venue.Hotel && s.Template ? InteriorRules.Staff(Venue.Hotel, h, 0, 1) : new List<Role>();
                return;
            }
            float occ = InteriorRules.Occupancy(s.Venue, h, m, d);
            int expected = (int)Math.Round(s.Capacity * occ * density);
            staffWanted = InteriorRules.Staff(s.Venue, h, expected, Math.Max(1, maxPeds / 2));
            customerTarget = InteriorRules.TargetCustomers(s.Capacity, occ, density, maxPeds - team.Count, staffWanted.Count);
        }

        private int Customers()
        {
            int n = 0;
            foreach (Npc c in npcs) if (!InteriorRules.IsStaff(c.Role) && (c.State == NpcState.Arriving || c.State == NpcState.Busy)) n++;
            return n;
        }

        private void Populate(Survey s, Ped me, int now)
        {
            if (npcs.Count + team.Count >= maxPeds) return;
            bool calm = incident == Threat.None;
            // Staff first: a place with customers and nobody behind the bar is not believable.
            if (calm)
            {
                Dictionary<Role, int> have = new Dictionary<Role, int>();
                foreach (Npc c in npcs) if (InteriorRules.IsStaff(c.Role)) { int k; have.TryGetValue(c.Role, out k); have[c.Role] = k + 1; }
                Dictionary<Role, int> want = new Dictionary<Role, int>();
                foreach (Role r in staffWanted)
                {
                    int w; want.TryGetValue(r, out w); want[r] = w + 1;
                    int h; have.TryGetValue(r, out h);
                    if (h < want[r]) { SpawnStaff(s, me, r, !s.Filled, now); break; }
                }
            }
            if (!calm || npcs.Count + team.Count >= maxPeds) return;
            int present = Customers();
            if (!s.Filled)
            {
                // The room is already lived in when you arrive: people are in place, out of your sight.
                for (int k = 0; k < 2 && present < customerTarget; k++)
                {
                    int made = SpawnGroup(s, me, true, now);
                    if (made == 0) break;
                    present += made;
                }
                if (present >= customerTarget || now - s.ReadyAt > 15000) s.Filled = true;
                return;
            }
            if (s.Venue == Venue.Residence || s.Venue == Venue.Hotel) return;   // residents do not "arrive" while you are inside
            float dtMin = 500f / MsPerGameMinute();
            double p = InteriorRules.ArrivalChance(customerTarget, present, InteriorRules.MeanStayMin(s.Venue, Hour()), dtMin, InteriorRules.MeanGroup(s.Venue));
            if (rng.NextDouble() < p) SpawnGroup(s, me, false, now);
        }

        // =================================================================== spawning
        private int SpawnGroup(Survey s, Ped me, bool warp, int now)
        {
            int size = s.Venue == Venue.Residence || s.Venue == Venue.Hotel ? 1 : InteriorRules.GroupSize(s.Venue, rng.NextDouble());
            size = Math.Min(size, Math.Max(1, maxPeds - npcs.Count - team.Count));
            bool inGroup = size > 1;
            Activity act = InteriorRules.CustomerActivity(s.Venue, FreeSpot(s, true, false, me, warp) != null, inGroup, rng.NextDouble());
            if (s.Venue == Venue.Restaurant && act == Activity.Wait && size > 1) act = Activity.Chat;   // waiting for a table together
            Spot first = PickSpot(s, act, me, warp, null);
            if (first == null) return 0;
            int group = nextGroup++;
            Npc lead = null; int made = 0;
            for (int i = 0; i < size; i++)
            {
                Activity a = act;
                Spot sp = i == 0 ? first : null;
                if (sp == null)
                {
                    if (act == Activity.Seat) sp = NearSpot(s, first.Pos, 4f, true, me, warp);
                    if (sp == null) { a = act == Activity.Seat ? Activity.Chat : act; sp = NearSpot(s, first.Pos, 3f, false, me, warp); }
                    if (sp == null) break;
                }
                Role role = s.Venue == Venue.Residence ? Role.Resident : s.Venue == Venue.Hotel ? Role.Guest : s.Venue == Venue.Hospital ? Role.Patient : Role.Customer;
                Npc n = Spawn(s, me, role, a, sp, warp, now);
                if (n == null) break;
                n.Group = group;
                if (lead == null) lead = n;
                else if (lead.Partner == null) { lead.Partner = n; n.Partner = lead; }
                made++;
            }
            return made;
        }

        private void SpawnStaff(Survey s, Ped me, Role r, bool warp, int now)
        {
            Activity a = InteriorRules.StaffActivity(r);
            Spot sp = StaffSpot(s, r, me, warp);
            if (sp == null) return;
            // Already at work when you arrive; later shifts come in through the door.
            Spawn(s, me, r, a, sp, warp, now);
        }

        private Npc Spawn(Survey s, Ped me, Role role, Activity act, Spot sp, bool warp, int now)
        {
            Vector3 at = warp ? sp.Pos : s.Door;
            if (!warp && Visible(s.Door) && Flat(s.Door, me.Position) < 20f && !(s.Venue == Venue.Office && s.Template)) return null;   // nobody appears in front of your eyes
            // First seconds: customers only appear where you are not looking (small rooms give up after 4 s).
            if (warp && !InteriorRules.IsStaff(role) && now - s.ReadyAt < 4000 && Visible(sp.Pos) && sp.Pos.DistanceTo(me.Position) < 30f) return null;
            Ped p = CreatePed(ModelFor(role, s.Venue), at, warp ? sp.Heading : HeadingTo(s.Door, sp.Pos));
            if (p == null) return null;
            Npc n = new Npc();
            n.Ped = p; n.Role = role; n.Act = act; n.Spot = sp; n.Since = now;
            n.Female = p.Gender == Gender.Female;
            sp.Owner = n;
            float stay = InteriorRules.IsStaff(role) || role == Role.Resident || role == Role.Guest
                ? 1e6f : InteriorRules.StayMin(s.Venue, Hour(), rng.NextDouble(), rng.NextDouble());
            if (warp && !InteriorRules.IsStaff(role) && stay < 1e5f) stay *= (float)(.15 + rng.NextDouble() * .85);   // already partway through their visit
            n.Until = now + (int)Math.Min(int.MaxValue / 4, stay * MsPerGameMinute());
            n.NextTalk = now + rng.Next(2000, 9000);
            npcs.Add(n);
            stSpawned++;
            if (warp) StartActivity(s, n, true, now);
            else { n.State = NpcState.Arriving; Walk(p, sp.Pos, 1f); }
            return n;
        }

        private Ped CreatePed(string model, Vector3 at, float heading)
        {
            Ped p = null;
            if (model != null)
            {
                Model m = new Model(model);
                if (m.IsInCdImage && m.IsValid && m.Request(1000))
                {
                    p = Ped.Create(m, at, heading);
                    m.MarkAsNoLongerNeeded();
                }
            }
            for (int tries = 0; p == null && tries < 2; tries++)
            {
                p = Ped.CreateRandom(at);
                if (p != null && (!p.IsHuman || IsCop(p))) { p.Delete(); p = null; }
            }
            if (p == null) return null;
            p.Heading = heading;
            p.IsPersistent = true;
            Function.Call(Hash.SET_PED_KEEP_TASK, p, true);
            return p;
        }

        private string ModelFor(Role r, Venue v)
        {
            string[] list = null;
            switch (r)
            {
                case Role.Bartender:
                    list = v == Venue.Nightclub ? new[] { "s_f_y_clubbar_01", "s_m_y_clubbar_01", "s_f_y_clubbar_02" }
                        : new[] { "s_m_y_barman_01", "s_f_y_bartender_01", "s_f_y_beachbarstaff_01" };
                    break;
                case Role.Waiter: list = new[] { "s_m_y_busboy_01", "s_f_y_bartender_01" }; break;
                case Role.Cook: list = new[] { "s_m_y_chef_01" }; break;
                case Role.Cleaner: list = new[] { "s_m_m_janitor", "s_f_m_maid_01" }; break;
                case Role.Security:
                    list = v == Venue.Lobby ? new[] { "s_m_m_fibsec_01" }
                        : v == Venue.Bar || v == Venue.Nightclub || v == Venue.StripClub ? new[] { "s_m_m_bouncer_01" } : new[] { "s_m_m_security_01" };
                    break;
                case Role.Receptionist:
                    list = v == Venue.Lobby ? new[] { "s_m_m_fiboffice_01", "s_m_m_fiboffice_02" }
                        : v == Venue.Hospital ? new[] { "s_f_y_scrubs_01" }
                        : v == Venue.Casino || v == Venue.Hotel ? new[] { "s_f_y_casino_01", "s_m_y_casino_01" } : new[] { "a_f_y_business_02", "a_f_y_business_01" };
                    break;
                case Role.Doctor: case Role.Coroner: list = new[] { "s_m_m_doctor_01" }; break;
                case Role.Nurse: list = new[] { "s_f_y_scrubs_01" }; break;
                case Role.Worker: list = new[] { "a_m_y_hipster_01", "a_f_y_hipster_01", "a_m_y_hipster_02" }; break;
                case Role.Customer:
                    if (v == Venue.Nightclub && rng.NextDouble() < .6) list = new[] { "a_m_y_clubcust_01", "a_m_y_clubcust_02", "a_m_y_clubcust_03", "a_f_y_clubcust_01", "a_f_y_clubcust_02", "a_f_y_clubcust_03" };
                    else if (v == Venue.Office || v == Venue.Lobby || (v == Venue.Casino && rng.NextDouble() < .4))
                        list = new[] { "a_m_y_business_01", "a_m_y_business_02", "a_m_y_business_03", "a_f_y_business_01", "a_f_y_business_02", "a_f_y_business_04", "a_m_m_business_01" };
                    break;
            }
            return list == null ? null : list[rng.Next(list.Length)];
        }

        // =================================================================== where people go
        private Spot FreeSpot(Survey s, bool seat, bool back, Ped me, bool hidden)
        {
            List<Spot> pool = new List<Spot>();
            foreach (Spot sp in s.Spots)
            {
                if (sp.Owner != null) continue;
                if (seat && !sp.ScenarioPoint) continue;
                if (back != sp.Back && !(seat && back)) continue;
                pool.Add(sp);
            }
            return Choose(pool, me, hidden);
        }

        private Spot Choose(List<Spot> pool, Ped me, bool hidden)
        {
            if (pool.Count == 0) return null;
            if (hidden)
            {
                List<Spot> unseen = new List<Spot>();
                foreach (Spot sp in pool) if (!Visible(sp.Pos) || sp.Pos.DistanceTo(me.Position) > 30f) unseen.Add(sp);
                if (unseen.Count > 0) pool = unseen;
            }
            return pool[rng.Next(pool.Count)];
        }

        private Spot PickSpot(Survey s, Activity a, Ped me, bool hidden, Spot near)
        {
            switch (a)
            {
                case Activity.Seat: return FreeSpot(s, true, false, me, hidden);
                case Activity.Dance:
                {
                    List<Spot> pool = new List<Spot>();
                    foreach (Spot sp in s.Spots) if (sp.Owner == null && !sp.Back && !sp.ScenarioPoint && Flat(sp.Pos, s.Hall) < 14f) pool.Add(sp);
                    return Choose(pool, me, hidden) ?? FreeSpot(s, false, false, me, hidden);
                }
                default:
                {
                    List<Spot> pool = new List<Spot>();
                    foreach (Spot sp in s.Spots) if (sp.Owner == null && !sp.Back && !sp.Chair && (!sp.ScenarioPoint || a == Activity.Wait)) pool.Add(sp);
                    return Choose(pool, me, hidden);
                }
            }
        }

        private Spot NearSpot(Survey s, Vector3 p, float r, bool seat, Ped me, bool hidden)
        {
            List<Spot> pool = new List<Spot>();
            foreach (Spot sp in s.Spots)
                if (sp.Owner == null && (seat ? sp.ScenarioPoint : !sp.Chair && !sp.ScenarioPoint) && sp.Pos.DistanceTo(p) < r) pool.Add(sp);
            return Choose(pool, me, hidden);
        }

        // Cooks in the kitchen, bartenders at the bar, security by the door.
        private Spot StaffSpot(Survey s, Role r, Ped me, bool hidden)
        {
            Spot best = null; float bestScore = float.MaxValue;
            foreach (Spot sp in s.Spots)
            {
                if (sp.Owner != null || sp.Chair) continue;
                float score;
                switch (r)
                {
                    case Role.Cook: score = (sp.Kitchen ? 0f : sp.Back ? 20f : 200f) - sp.DistDoor * .2f; break;
                    case Role.Bartender: score = sp.Bar ? Flat(sp.Pos, s.Hall) * .1f : (sp.Back ? 60f : 30f) + Flat(sp.Pos, s.Hall); break;
                    case Role.Security: score = Math.Abs(sp.DistDoor - 3f) + (sp.SeenFromDoor ? 0f : 30f); break;
                    case Role.Receptionist: score = Math.Abs(sp.DistDoor - 6f) + (sp.SeenFromDoor ? 0f : 20f) + (sp.Back ? 40f : 0f); break;
                    case Role.Coroner: score = sp.Back ? (float)rng.NextDouble() * 5f : 50f; break;
                    default: score = (float)rng.NextDouble() * 20f + (sp.Back && r != Role.Cleaner ? 15f : 0f); break;
                }
                if (score < bestScore) { bestScore = score; best = sp; }
            }
            return best;
        }

        // =================================================================== activities
        private void StartActivity(Survey s, Npc n, bool warp, int now)
        {
            Ped p = n.Ped;
            Vector3 pos = n.Spot != null ? n.Spot.Pos : p.Position;
            n.State = NpcState.Busy;
            n.Step = 0; n.NextStep = now + (n.Act == Activity.Clean ? rng.Next(25000, 45000) : rng.Next(3000, 8000));
            switch (n.Act)
            {
                case Activity.Seat:
                    if (n.Spot != null && n.Spot.ScenarioPoint)
                    {
                        if (warp) Function.Call(Hash.TASK_USE_NEAREST_SCENARIO_TO_COORD_WARP, p, pos.X, pos.Y, pos.Z, 1.5f, 0);
                        else Function.Call(Hash.TASK_USE_NEAREST_SCENARIO_TO_COORD, p, pos.X, pos.Y, pos.Z, 1.5f, 0);
                    }
                    else Scenario(p, "WORLD_HUMAN_STAND_IMPATIENT", pos, n.Spot != null ? n.Spot.Heading : p.Heading, warp);
                    break;
                case Activity.Dance:
                    if (!Dance(p)) Scenario(p, "WORLD_HUMAN_PARTYING", pos, p.Heading, warp);
                    break;
                case Activity.Serve:
                case Activity.Wander:
                    if (warp) p.PositionNoOffset = pos;
                    n.Step = 0; n.NextStep = now;
                    break;
                case Activity.Medic:
                    if (n.Role == Role.Nurse) { n.Step = 0; n.NextStep = now; break; }
                    Scenario(p, InteriorRules.Scenario(n.Act, s.Venue, n.Role, n.Female), pos, FaceHall(s, pos), warp);
                    break;
                case Activity.Chat:
                {
                    float h = n.Partner != null && n.Partner.Ped != null && n.Partner.Ped.Exists() ? HeadingTo(pos, n.Partner.Spot != null ? n.Partner.Spot.Pos : n.Partner.Ped.Position) : FaceHall(s, pos);
                    Scenario(p, "WORLD_HUMAN_HANG_OUT_STREET", pos, h, warp);
                    break;
                }
                case Activity.Guard:
                    Scenario(p, "WORLD_HUMAN_GUARD_STAND", pos, HeadingTo(pos, s.Door), warp);
                    break;
                default:
                {
                    string scen = InteriorRules.Scenario(n.Act, s.Venue, n.Role, n.Female) ?? "WORLD_HUMAN_STAND_IMPATIENT";
                    float h = n.Act == Activity.Tend || n.Act == Activity.Watch ? FaceHall(s, pos) : (n.Spot != null ? n.Spot.Heading : p.Heading);
                    Scenario(p, scen, pos, h, warp);
                    break;
                }
            }
        }

        private static float FaceHall(Survey s, Vector3 pos) { return Flat(pos, s.Hall) < 1f ? HeadingTo(pos, s.Door) : HeadingTo(pos, s.Hall); }

        private static void Scenario(Ped p, string name, Vector3 pos, float heading, bool warp)
        {
            Function.Call(Hash.TASK_START_SCENARIO_AT_POSITION, p, name, pos.X, pos.Y, pos.Z, heading, 0, false, warp);
        }

        private static void Walk(Ped p, Vector3 to, float speed)
        {
            Function.Call(Hash.TASK_FOLLOW_NAV_MESH_TO_COORD, p, to.X, to.Y, to.Z, speed, -1, .6f, 0, 40000.0f);
        }

        private bool Dance(Ped p)
        {
            string dict = DanceDicts[(p.Gender == Gender.Female ? 1 : 0) + 2 * rng.Next(2)];
            Function.Call(Hash.REQUEST_ANIM_DICT, dict);
            if (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict)) return false;   // ready next time; a scenario covers now
            Function.Call(Hash.TASK_PLAY_ANIM, p, dict, DanceClips[rng.Next(DanceClips.Length)], 4f, -4f, -1, 1, (float)(.85 + rng.NextDouble() * .3), false, false, false);
            return true;
        }

        private static void Say(Ped p, string line)
        {
            Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, p, line, "SPEECH_PARAMS_FORCE_NORMAL", 0);
        }

        // =================================================================== per-person update
        private void UpdateNpcs(Survey s, Ped me, int now)
        {
            int budget = Math.Min(npcs.Count, 8);
            for (int k = 0; k < budget && npcs.Count > 0; k++)
            {
                if (cursor >= npcs.Count) cursor = 0;
                Npc n = npcs[cursor];
                if (!UpdateOne(s, n, me, now)) { Drop(n); npcs.RemoveAt(cursor); continue; }
                cursor++;
            }
        }

        private void Drop(Npc n)
        {
            if (n.Spot != null && n.Spot.Owner == n) n.Spot.Owner = null;
            if (n.Partner != null && n.Partner.Partner == n) n.Partner.Partner = null;
        }

        // false = this person is gone from the room.
        private bool UpdateOne(Survey s, Npc n, Ped me, int now)
        {
            Ped p = n.Ped;
            if (p == null || !p.Exists()) return false;
            if (p.IsDead) { p.MarkAsNoLongerNeeded(); return false; }
            float dMe = p.Position.DistanceTo(me.Position);

            // Witness memory: who saw you, and where.
            if (!n.Fled && dMe < 30f && Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, p, me, 17)) { n.SeenAt = now; n.SeenPos = me.Position; }
            if (p.IsFleeing && n.State != NpcState.Panicked) { n.State = NpcState.Panicked; n.Fled = true; n.Until = now + 30000; }

            switch (n.State)
            {
                case NpcState.Arriving:
                    if (n.Spot == null) { Leave(s, n, now); break; }
                    if (Flat(p.Position, n.Spot.Pos) < 1.4f || now - n.Since > 40000) StartActivity(s, n, false, now);
                    break;

                case NpcState.Busy:
                    if (now >= n.Until && !InteriorRules.IsStaff(n.Role)) { Pay(s, n, now); break; }
                    Routine(s, n, me, now);
                    if (conversations && n.Act == Activity.Chat && now >= n.NextTalk && dMe < 18f)
                    {
                        Say(p, n.Talked ? "CHAT_RESP" : "CHAT_STATE");
                        n.Talked = !n.Talked;
                        n.NextTalk = now + rng.Next(6000, 15000);
                    }
                    break;

                case NpcState.Paying:
                    if (now >= n.NextStep) Leave(s, n, now);
                    break;

                case NpcState.Leaving:
                {
                    bool atDoor = Flat(p.Position, s.Door) < 2.5f;
                    if (s.Template)
                    {
                        if (atDoor && (!p.IsOnScreen || now - n.NextStep > 12000) || now - n.NextStep > 60000 && !p.IsOnScreen) { p.Delete(); return false; }
                    }
                    else if (atDoor || now - n.NextStep > 45000)
                    {
                        // Out in the street they become ordinary passers-by.
                        if (!p.IsOnScreen && dMe > 25f) p.Delete();
                        else
                        {
                            Function.Call(Hash.TASK_WANDER_STANDARD, p, 10f, 10);
                            p.MarkAsNoLongerNeeded();
                        }
                        return false;
                    }
                    break;
                }

                case NpcState.Panicked:
                    if (now >= n.Until && incident == Threat.None)
                    {
                        if (InteriorRules.IsStaff(n.Role) && !n.Fled) { StartActivity(s, n, false, now); break; }
                        Leave(s, n, now);
                    }
                    else if (n.Fled && dMe > 60f && !p.IsOnScreen) { p.Delete(); return false; }
                    break;

                case NpcState.Witness:
                    WitnessStep(s, n, me, now);
                    break;
            }
            return true;
        }

        // The little loops of work: waiters between the kitchen and the tables, nurses between patients, cleaners room to room.
        private void Routine(Survey s, Npc n, Ped me, int now)
        {
            if (now < n.NextStep) return;
            Ped p = n.Ped;
            switch (n.Act)
            {
                case Activity.Serve:
                {
                    if (n.Step % 2 == 0)
                    {
                        Spot pass = KitchenPass(s);
                        n.Target = pass != null ? pass.Pos : s.Hall;
                        Walk(p, n.Target, 1f);
                        n.NextStep = now + 9000;
                    }
                    else
                    {
                        Npc guest = RandomSeated();
                        n.Target = guest != null ? guest.Ped.Position : s.Hall;
                        Walk(p, n.Target, 1f);
                        n.NextStep = now + 10000;
                    }
                    n.Step++;
                    break;
                }
                case Activity.Medic:
                    if (n.Role != Role.Nurse) { n.NextStep = now + 60000; break; }
                    if (n.Step % 2 == 0)
                    {
                        Npc pt = RandomSeated();
                        Vector3 to = pt != null ? pt.Ped.Position + pt.Ped.RightVector * .9f : s.Hall;
                        Walk(p, to, 1f);
                        n.NextStep = now + 8000;
                    }
                    else
                    {
                        Scenario(p, "WORLD_HUMAN_CLIPBOARD", p.Position, p.Heading, false);
                        n.NextStep = now + rng.Next(8000, 16000);
                    }
                    n.Step++;
                    break;
                case Activity.Clean:
                {
                    Spot to = Choose(FreeList(s), me, false);
                    if (to != null && to != n.Spot)
                    {
                        if (n.Spot != null && n.Spot.Owner == n) n.Spot.Owner = null;
                        n.Spot = to; to.Owner = n;
                        n.State = NpcState.Arriving; n.Since = now;
                        Walk(p, to.Pos, 1f);
                    }
                    n.NextStep = now + rng.Next(25000, 45000);
                    break;
                }
                case Activity.Wander:
                    Function.Call(Hash.TASK_WANDER_IN_AREA, p, s.Hall.X, s.Hall.Y, s.Hall.Z, 10f, 2f, 6f);
                    n.NextStep = now + 60000;
                    break;
                default:
                    n.NextStep = now + 60000;
                    break;
            }
        }

        private List<Spot> FreeList(Survey s)
        {
            List<Spot> l = new List<Spot>();
            foreach (Spot sp in s.Spots) if (sp.Owner == null && !sp.Chair && !sp.ScenarioPoint) l.Add(sp);
            return l;
        }

        private static Spot KitchenPass(Survey s)
        {
            Spot best = null; float bd = float.MaxValue;
            foreach (Spot sp in s.Spots)
            {
                if (!(sp.Kitchen || sp.Bar || sp.Back)) continue;
                float d = Flat(sp.Pos, s.Hall) + (sp.Kitchen ? 0f : sp.Bar ? 4f : 8f);
                if (d < bd) { bd = d; best = sp; }
            }
            return best;
        }

        private Npc RandomSeated()
        {
            List<Npc> l = new List<Npc>();
            foreach (Npc c in npcs) if (c.State == NpcState.Busy && (c.Act == Activity.Seat || c.Act == Activity.Wait) && c.Ped != null && c.Ped.Exists()) l.Add(c);
            return l.Count == 0 ? null : l[rng.Next(l.Count)];
        }

        // Settle the bill at the counter (restaurants, bars), then go.
        private void Pay(Survey s, Npc n, int now)
        {
            Spot bar = null;
            if (s.Venue == Venue.Restaurant || s.Venue == Venue.Bar || s.Venue == Venue.Casino)
                foreach (Spot sp in s.Spots) if (sp.Bar && sp.Owner == null) { bar = sp; break; }
            if (n.Spot != null && n.Spot.Owner == n) n.Spot.Owner = null;
            if (bar == null) { Leave(s, n, now); return; }
            n.Ped.Task.ClearAll();
            Walk(n.Ped, bar.Pos, 1f);
            n.State = NpcState.Paying;
            n.NextStep = now + 12000;
            if (n.Partner != null && n.Partner.State == NpcState.Busy) Leave(s, n.Partner, now);
        }

        private void Leave(Survey s, Npc n, int now)
        {
            if (n.Spot != null && n.Spot.Owner == n) n.Spot.Owner = null;
            n.Spot = null;
            n.State = NpcState.Leaving;
            n.NextStep = now;
            n.Ped.Task.ClearAll();
            Walk(n.Ped, s.Door, 1f);
            if (n.Partner != null && (n.Partner.State == NpcState.Busy || n.Partner.State == NpcState.Paying)) Leave(s, n.Partner, now);
        }

        // Staff notice you in the kitchen or behind the counter. No barrier: just people reacting.
        private void StaffWarn(Survey s, Ped me, int now)
        {
            if (now < nextStaffWarn || incident != Threat.None) return;
            Spot mine = Nearest(s, me.Position);
            if (mine == null || !(mine.Kitchen || mine.Back && mine.Conceal > .6f)) return;
            foreach (Npc n in npcs)
            {
                if (!InteriorRules.IsStaff(n.Role) || n.Role == Role.Security || n.State != NpcState.Busy) continue;
                if (n.Ped.Position.DistanceTo(me.Position) > 9f || !Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, n.Ped, me, 17)) continue;
                Function.Call(Hash.TASK_LOOK_AT_ENTITY, n.Ped, me, 6000, 0, 2);
                GTA.UI.Screen.ShowSubtitle(RoleName(n.Role) + " : \"Hey! Staff only back here.\"", 3500);
                nextStaffWarn = now + 45000;
                return;
            }
        }

        private static Spot Nearest(Survey s, Vector3 p)
        {
            Spot best = null; float bd = 2.5f * 2.5f;
            foreach (Spot sp in s.Spots) { float d = sp.Pos.DistanceToSquared(p); if (d < bd) { bd = d; best = sp; } }
            return best;
        }

        private static string RoleName(Role r)
        {
            switch (r)
            {
                case Role.Bartender: return "Bartender";
                case Role.Waiter: return "Waiter";
                case Role.Cook: return "Cook";
                case Role.Cleaner: return "Cleaner";
                case Role.Security: return "Security";
                case Role.Receptionist: return "Receptionist";
                case Role.Doctor: return "Doctor";
                case Role.Nurse: return "Nurse";
                case Role.Coroner: return "Coroner";
                case Role.Resident: return "Resident";
                case Role.Guest: return "Hotel guest";
                case Role.Patient: return "Patient";
                default: return "Client";
            }
        }

        // =================================================================== threats, panic, 911
        private void UpdateThreat(Survey s, Ped me, int now)
        {
            Threat t = Threat.None;
            Ped aimed = null;
            OutputArgument ent = new OutputArgument();
            if (Function.Call<bool>(Hash.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT, Game.Player, ent))
            {
                Entity e = Entity.FromHandle(ent.GetResult<int>());
                aimed = e as Ped;
            }
            bool armed = me.Weapons.Current != null && me.Weapons.Current.Hash != WeaponHash.Unarmed;
            if (me.IsShooting) t = Threat.Gunfire;
            else if (aimed != null && aimed.IsHuman && !IsCop(aimed)) t = Threat.AimedAt;
            else if (Function.Call<bool>(Hash.IS_PED_IN_MELEE_COMBAT, me)) t = Threat.Assault;
            else if (armed) t = Threat.Brandish;
            if (t != Threat.None) lastThreatAt = now;

            if (t > incident)
            {
                incident = t; incidentAt = now;
                foreach (Npc n in npcs)
                {
                    if (n.State == NpcState.Leaving && t < Threat.Gunfire) continue;
                    bool sees = t == Threat.Gunfire || n.Ped.Position.DistanceTo(me.Position) < 20f && Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, n.Ped, me, 17);
                    if (sees) React(n, t, aimed != null && aimed == n.Ped, me, now);
                }
                if (staffCalls && t >= Threat.Brandish && pendingCall == null && InteriorRules.WillCall(t, rng.NextDouble())) PlanCall(t, me, now);
            }
            else if (t == Threat.AimedAt && aimed != null)
            {
                foreach (Npc n in npcs) if (n.Ped == aimed && n.Panic != Panic.HandsUp && n.Panic != Panic.Flee) React(n, t, true, me, now);
            }
            // Calm returns slowly; most people who were scared leave anyway.
            if (incident != Threat.None && now - lastThreatAt > 60000) { incident = Threat.None; Log("CALM in " + s.Name); }
        }

        private void React(Npc n, Threat t, bool aimedAtMe, Ped me, int now)
        {
            Ped p = n.Ped;
            Panic pn = InteriorRules.React(t, n.Role, aimedAtMe, rng.NextDouble());
            n.Panic = pn;
            if (pn == Panic.Wary) { Function.Call(Hash.TASK_LOOK_AT_ENTITY, p, me, 8000, 0, 2); Say(p, "GENERIC_SHOCKED_MED"); return; }
            if (n.Spot != null && n.Spot.Owner == n) n.Spot.Owner = null;
            n.Spot = null;
            n.State = NpcState.Panicked;
            p.Task.ClearAllImmediately();
            switch (pn)
            {
                case Panic.Flee:
                    Function.Call(Hash.TASK_SMART_FLEE_PED, p, me, 80f, -1, false, false);
                    n.Fled = true; n.Until = now + 30000;
                    Say(p, "GENERIC_FRIGHTENED_HIGH");
                    break;
                case Panic.Cower: p.Task.Cower(40000); n.Until = now + 40000; Say(p, "GENERIC_FRIGHTENED_HIGH"); break;
                case Panic.HandsUp: p.Task.HandsUp(15000); n.Until = now + 15000; Say(p, "GENERIC_FRIGHTENED_MED"); break;
                case Panic.Film:
                    Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p, "WORLD_HUMAN_MOBILE_FILM_SHOCKING", 0, true);
                    n.Until = now + 25000;
                    break;
                default:
                    Function.Call(Hash.TASK_STAND_STILL, p, 6000);
                    Function.Call(Hash.TASK_LOOK_AT_ENTITY, p, me, 6000, 0, 2);
                    n.Until = now + 6000;
                    break;
            }
        }

        private void PlanCall(Threat t, Ped me, int now)
        {
            Npc caller = null;
            foreach (Npc n in npcs)
            {
                if (n.Ped == null || !n.Ped.Exists() || n.Ped.IsDead || n.Panic == Panic.HandsUp) continue;
                if (caller == null || InteriorRules.IsStaff(n.Role) && !InteriorRules.IsStaff(caller.Role)) caller = n;
            }
            if (caller == null) return;
            pendingCall = new PendingCall();
            pendingCall.Caller = caller; pendingCall.Threat = t; pendingCall.Stars = InteriorRules.StarsForCall(t);
            pendingCall.At = now + InteriorRules.CallDelayMs(t, rng.NextDouble());
            pendingCall.Who = RoleName(caller.Role);
            Log("CALL planned by " + pendingCall.Who + " threat=" + t + " in " + (pendingCall.At - now) / 1000 + "s");
        }

        private void PlanIntrusionCall(Npc resident, int now)
        {
            if (!intrusionCalls || pendingCall != null) return;
            pendingCall = new PendingCall();
            pendingCall.Caller = resident; pendingCall.Threat = Threat.Brandish; pendingCall.Stars = 1;
            pendingCall.At = now + 40000; pendingCall.Who = RoleName(resident.Role);
        }

        private void CallTick(Ped me, int now)
        {
            PendingCall c = pendingCall;
            if (c == null || now < c.At) return;
            Ped p = c.Caller.Ped;
            if (p == null || !p.Exists() || p.IsDead) { pendingCall = null; Log("CALL cancelled (caller down)"); return; }
            OutputArgument ent = new OutputArgument();
            if (Function.Call<bool>(Hash.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT, Game.Player, ent) && ent.GetResult<int>() == p.Handle)
            {
                c.At = now + 10000;   // you hold him up: he hides his phone
                return;
            }
            pendingCall = null;
            Wanted w = Game.Player.Wanted;
            if (w.WantedLevel < c.Stars)
            {
                w.SetWantedLevel(c.Stars, false);
                w.ApplyWantedLevelChangeNow(false);
            }
            PublishTip(me.Position, now);
            stCalls++;
            Notify("~r~911~s~ : " + c.Who + " called the police from " + (survey != null ? survey.Name : Street(me.Position)) + ".");
            Log("CALL made by " + c.Who + " stars=" + c.Stars);
        }

        // =================================================================== cleanup
        private void ReleaseNpcs(Ped me, bool hard)
        {
            foreach (Npc n in npcs)
            {
                Ped p = n.Ped;
                if (p == null || !p.Exists()) continue;
                bool far = me == null || !me.Exists() || p.Position.DistanceTo(me.Position) > 40f;
                if (hard || far || !p.IsOnScreen) p.Delete(); else p.MarkAsNoLongerNeeded();
            }
            npcs.Clear();
            cursor = 0;
            pendingCall = null;
        }
    }
}
