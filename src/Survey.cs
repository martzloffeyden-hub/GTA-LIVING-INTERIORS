using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace LivingInteriors
{
    // A walkable point of the room (taken from the game's own navigation mesh).
    public sealed class Spot
    {
        public Vector3 Pos;
        public float Heading;
        public bool ScenarioPoint;   // the game has a seat/use point here (chairs, stools, desks)
        public bool Chair;           // a loose chair prop sits here
        public bool Back;            // back of house: kitchen, office, storeroom, out of sight
        public bool Bar;             // near the bar / counter
        public bool Kitchen;
        public bool SeenFromDoor, SeenFromHall;
        public float Conceal, DistDoor;
        public Npc Owner;
        public bool Cleared;         // searched by the police
        public int Index;
    }

    // What the walk-through of a room found. Built over several ticks so the frame rate never drops.
    public sealed class Survey
    {
        public readonly int Interior, NameHash;
        public readonly Vector3 Origin, Door, Start;
        public Vector3 Hall;
        public readonly List<Spot> Spots = new List<Spot>();
        public readonly Queue<Vector3> Candidates = new Queue<Vector3>();
        public Features F;
        public int Stage, Cursor;
        public bool Ready;
        public Venue Venue = Venue.Unknown;
        public string Name;
        public bool Known, Template;
        public int Capacity, Seats;
        public int ReadyAt;
        public bool Filled, Greeted, TeamSent;

        public Survey(int interior, Vector3 origin, Vector3 door, Vector3 start, int nameHash)
        {
            Interior = interior; Origin = origin; Door = door; Start = start; NameHash = nameHash;
        }

        public int CountBack() { int n = 0; foreach (Spot s in Spots) if (s.Back) n++; return n; }
    }

    public sealed partial class InteriorsScript
    {
        private const int MaxSpots = 48;
        private readonly Dictionary<int, int> placeIds = new Dictionary<int, int>();

        private void SurveyStep(Ped me, int now)
        {
            Survey s = survey;
            if (s == null || s.Ready) return;
            switch (s.Stage)
            {
                case 0: Candidates(s, me); s.Stage = 1; break;
                case 1: Sample(s, me); break;
                case 2: Furniture(s, me); s.Stage = 3; s.Cursor = 0; break;
                case 3: Scenarios(s); break;
                case 4: Sightlines(s, me); break;
                case 5: Finish(s, me, now); break;
            }
        }

        // Rings around where you stand and around the room's origin, on your floor.
        private static void Candidates(Survey s, Ped me)
        {
            Vector3 c0 = me.Position;
            s.Candidates.Enqueue(c0);
            s.Candidates.Enqueue(s.Door);
            for (float r = 2f; r <= 32f; r += 2.5f)
            {
                int n = Math.Max(6, (int)(r * 1.2f));
                for (int i = 0; i < n; i++)
                {
                    double a = (i + (r * .37)) * Math.PI * 2.0 / n;
                    s.Candidates.Enqueue(new Vector3(c0.X + (float)Math.Cos(a) * r, c0.Y + (float)Math.Sin(a) * r, c0.Z));
                }
            }
            Vector3 o = s.Origin;
            if (Flat(o, c0) > 8f && Math.Abs(o.Z - c0.Z) < 6f)
                for (float r = 0f; r <= 16f; r += 4f)
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4.0;
                        s.Candidates.Enqueue(new Vector3(o.X + (float)Math.Cos(a) * r, o.Y + (float)Math.Sin(a) * r, c0.Z));
                    }
        }

        // Snap each candidate to the navigation mesh; keep it if it is in this very interior.
        private void Sample(Survey s, Ped me)
        {
            for (int k = 0; k < 10 && s.Candidates.Count > 0 && s.Spots.Count < MaxSpots; k++)
            {
                Vector3 c = s.Candidates.Dequeue();
                Vector3 p = SafeCoord(c + new Vector3(0f, 0f, .5f), false, 0);   // no pavement indoors
                if (p == Vector3.Zero || Math.Abs(p.Z - me.Position.Z) > 3.5f) continue;
                if (InteriorAt(p + new Vector3(0f, 0f, .6f)) != s.Interior) continue;
                bool dup = false;
                foreach (Spot o in s.Spots) if (o.Pos.DistanceToSquared(p) < 1.6f * 1.6f) { dup = true; break; }
                if (dup) continue;
                Spot sp = new Spot();
                sp.Pos = p; sp.Heading = (float)(rng.NextDouble() * 360.0); sp.Index = s.Spots.Count;
                s.Spots.Add(sp);
            }
            if (s.Candidates.Count == 0 || s.Spots.Count >= MaxSpots) s.Stage = 2;
        }

        // Loose furniture of the room (chairs, stools, fridges, slot machines...) by model, names from the game's list.
        private void Furniture(Survey s, Ped me)
        {
            Features f = s.F;
            Vector3 c = Centroid(s);
            foreach (Prop p in World.GetNearbyProps(c, 35f))
            {
                if (p == null || !p.Exists() || InteriorOf(p) != s.Interior) continue;
                PropKind k = PropCatalog.Of(p.Model.Hash);
                switch (k)
                {
                    case PropKind.Seat:
                        f.Seats++;
                        if (s.Spots.Count < MaxSpots + 24)
                        {
                            Spot sp = new Spot();
                            sp.Pos = p.Position; sp.Heading = p.Heading; sp.Chair = true; sp.Index = s.Spots.Count;
                            s.Spots.Add(sp);
                        }
                        break;
                    case PropKind.Kitchen: f.Kitchen++; Mark(s, p.Position, true, false); break;
                    case PropKind.Bar: f.Bar++; Mark(s, p.Position, false, true); break;
                    case PropKind.Bed: f.Bed++; break;
                    case PropKind.Office: f.Office++; break;
                    case PropKind.Casino: f.Casino++; break;
                    case PropKind.Medical: f.Medical++; break;
                    case PropKind.Toilet: f.Toilet++; break;
                    case PropKind.Staff: f.Staff++; break;
                    case PropKind.Shop: f.Shop++; break;
                }
            }
            // The game's own scenario types say a lot: bar stools, computer desks, strip-club rails.
            f.BarScenario = ScenarioType(c, "PROP_HUMAN_SEAT_BAR", 30f);
            f.ComputerScenario = ScenarioType(c, "PROP_HUMAN_SEAT_COMPUTER", 30f);
            f.StripScenario = ScenarioType(c, "WORLD_HUMAN_STRIP_WATCH_STAND", 30f) || ScenarioType(c, "PROP_HUMAN_SEAT_STRIP_WATCH", 30f);
            // The map icon the game put at this door, if any.
            float best = 45f;
            foreach (Blip b in World.GetAllBlips())
            {
                if (b == null || !b.Exists()) continue;
                float d = Flat(b.Position, s.Door);
                if (d < best) { best = d; f.BlipSprite = (int)b.Sprite; }
            }
            s.F = f;
        }

        private static void Mark(Survey s, Vector3 p, bool kitchen, bool bar)
        {
            Spot near = null; float best = 3.5f * 3.5f;
            foreach (Spot sp in s.Spots) { float d = sp.Pos.DistanceToSquared(p); if (d < best) { best = d; near = sp; } }
            if (near == null) return;
            if (kitchen) { near.Kitchen = true; near.Back = true; }
            if (bar) near.Bar = true;
        }

        private static bool ScenarioType(Vector3 c, string type, float r)
        {
            return Function.Call<bool>(Hash.DOES_SCENARIO_OF_TYPE_EXIST_IN_AREA, c.X, c.Y, c.Z, type, r, true);
        }

        private void Scenarios(Survey s)
        {
            for (int k = 0; k < 10 && s.Cursor < s.Spots.Count; k++, s.Cursor++)
            {
                Spot sp = s.Spots[s.Cursor];
                sp.ScenarioPoint = Function.Call<bool>(Hash.DOES_SCENARIO_EXIST_IN_AREA, sp.Pos.X, sp.Pos.Y, sp.Pos.Z, 1.3f, true);
            }
            if (s.Cursor >= s.Spots.Count)
            {
                s.Hall = HallOf(s);
                s.Stage = 4; s.Cursor = 0;
            }
        }

        // What can be seen from the door and from the middle of the room: hiding places are what cannot.
        private void Sightlines(Survey s, Ped me)
        {
            Vector3 up = new Vector3(0f, 0f, 1.1f);
            for (int k = 0; k < 6 && s.Cursor < s.Spots.Count; k++, s.Cursor++)
            {
                Spot sp = s.Spots[s.Cursor];
                sp.DistDoor = Flat(sp.Pos, s.Door);
                sp.SeenFromDoor = sp.DistDoor < 2f || ClearLine(s.Door + up, sp.Pos + up, me);
                sp.SeenFromHall = Flat(sp.Pos, s.Hall) < 2f || ClearLine(s.Hall + up, sp.Pos + up, me);
                if (!sp.SeenFromDoor && !sp.SeenFromHall && sp.DistDoor > 8f) sp.Back = true;
                sp.Conceal = InteriorRules.Concealment(sp.SeenFromDoor, sp.SeenFromHall, sp.DistDoor, sp.Back);
            }
            if (s.Cursor >= s.Spots.Count) s.Stage = 5;
        }

        private void Finish(Survey s, Ped me, int now)
        {
            foreach (Spot sp in s.Spots) if (sp.ScenarioPoint || sp.Chair) s.Seats++;
            // Exact identity first: a known place or the building you came in through.
            if (door != null && door.TemplateId == s.Interior)
            {
                s.Venue = door.Venue; s.Name = door.Address; s.Template = true;
            }
            else
            {
                foreach (Place p in InteriorRules.Known)
                    if (PlaceId(p) == s.Interior) { s.Venue = p.Venue; s.Name = p.Name; s.Known = true; break; }
                if (!s.Known) s.Venue = InteriorRules.Classify(s.F);
            }
            if (s.Name == null) s.Name = Street(s.Door);
            s.Capacity = InteriorRules.Capacity(s.Venue, s.Spots.Count, s.Seats);
            s.Ready = true;
            s.ReadyAt = now;
            Log("SURVEY " + s.Interior + " venue=" + s.Venue + " name=" + s.Name + " spots=" + s.Spots.Count + " seats=" + s.Seats +
                " back=" + s.CountBack() + " cap=" + s.Capacity + " blip=" + s.F.BlipSprite + " props[seat " + s.F.Seats + " kitchen " + s.F.Kitchen +
                " bar " + s.F.Bar + " bed " + s.F.Bed + " office " + s.F.Office + " casino " + s.F.Casino + " med " + s.F.Medical + "]" +
                " scen[bar " + s.F.BarScenario + " pc " + s.F.ComputerScenario + " strip " + s.F.StripScenario + "]");
            if (s.Venue == Venue.Unknown || s.Spots.Count < 3) return;
            int last;
            if (!announced.TryGetValue(s.Interior, out last) || now - last > 300000)
            {
                announced[s.Interior] = now;
                int occ = (int)Math.Round(InteriorRules.Occupancy(s.Venue, Hour(), Minute(), Day()) * 100f);
                Notify("~b~" + s.Name + "~s~ - " + InteriorRules.VenueName(s.Venue) +
                    (InteriorRules.IsOpen(s.Venue, Hour()) || s.Venue == Venue.Residence || s.Venue == Venue.Hotel ? (occ > 0 ? ", crowd " + occ + " %" : "") : ", ~o~closed~s~"));
            }
        }

        private int PlaceId(Place p)
        {
            int key = (int)(p.X * 10f) * 31 + (int)(p.Y * 10f);
            int id;
            if (placeIds.TryGetValue(key, out id) && id != 0) return id;
            id = InteriorAt(new Vector3(p.X, p.Y, p.Z));
            placeIds[key] = id;
            return id;
        }

        private static Vector3 Centroid(Survey s)
        {
            if (s.Spots.Count == 0) return s.Start;
            Vector3 c = Vector3.Zero;
            foreach (Spot sp in s.Spots) c += sp.Pos;
            return c / s.Spots.Count;
        }

        // The spot with the most room around it: the main hall.
        private static Vector3 HallOf(Survey s)
        {
            Vector3 c = Centroid(s);
            Spot best = null; int bestN = -1;
            foreach (Spot a in s.Spots)
            {
                if (a.Chair) continue;
                int n = 0;
                foreach (Spot b in s.Spots) if (a.Pos.DistanceToSquared(b.Pos) < 36f) n++;
                if (n > bestN || n == bestN && best != null && a.Pos.DistanceToSquared(c) < best.Pos.DistanceToSquared(c)) { bestN = n; best = a; }
            }
            return best != null ? best.Pos : c;
        }
    }
}
