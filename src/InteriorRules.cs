using System;
using System.Collections.Generic;

namespace LivingInteriors
{
    public enum Venue { Unknown, Residence, Hotel, Office, Lobby, Bar, Nightclub, StripClub, Casino, Restaurant, Shop, Hospital, Morgue, Arena, Studio, Industrial }
    public enum Role { Customer, Resident, Bartender, Waiter, Cook, Cleaner, Security, Receptionist, Worker, Doctor, Nurse, Patient, Coroner, Guest }
    public enum Activity { Seat, Drink, Chat, Phone, Dance, Watch, Browse, Wait, Work, Clean, Guard, Cook, Serve, Tend, Wander, Medic }
    public enum Threat { None, Brandish, AimedAt, Assault, Gunfire }
    public enum Panic { Wary, Flee, Cower, HandsUp, Film, Freeze }
    public enum ZoneClass { None, Beach, Upscale, Business, Tourist, Midtown, Working }
    public enum Template { None = -1, Studio = 0, Apartment, Integrity, DelPerroHeights, HighLife, OfficeArcadius, OfficeMazeBank, OfficeLomBank, OfficeMazeWest, Penthouse }
    public enum PropKind { None, Seat, Kitchen, Bar, Bed, Office, Casino, Medical, Toilet, Staff, Shop }

    // A known place: real coordinates (bob74_ipl) of an interior the game already has.
    public struct Place
    {
        public string Name; public float X, Y, Z; public Venue Venue; public string Ipl;
        public Place(string name, float x, float y, float z, Venue v, string ipl) { Name = name; X = x; Y = y; Z = z; Venue = v; Ipl = ipl; }
    }

    // What a survey of the room found (counts of furniture by kind, scenario types, nearby map blip).
    public struct Features
    {
        public int Seats, Kitchen, Bar, Bed, Office, Casino, Medical, Toilet, Staff, Shop;
        public bool BarScenario, ComputerScenario, StripScenario;
        public int BlipSprite;
    }

    public struct DoorPlan
    {
        public Template Template; public Venue Venue;
        public DoorPlan(Template t, Venue v) { Template = t; Venue = v; }
    }

    // Pure rules (no GTA types) so they can be unit tested outside the game.
    public static class InteriorRules
    {
        public static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }

        private static int Wrap(int hour) { return ((hour % 24) + 24) % 24; }

        // ================================================================== places
        // Template interiors used behind the facades of ordinary buildings (each sits at its real spot in the game files).
        public static readonly Place[] Templates =
        {
            new Place("studio", 261.4586f, -998.8196f, -99.00863f, Venue.Residence, null),
            new Place("apartment", 347.2686f, -999.2955f, -99.19622f, Venue.Residence, null),
            new Place("upscale apartment", -35.31277f, -580.4199f, 88.71221f, Venue.Residence, null),
            new Place("sea-view apartment", -1477.14f, -538.7499f, 55.5264f, Venue.Residence, null),
            new Place("high-end apartment", -1462.281f, -539.6276f, 72.44434f, Venue.Residence, "mpbusiness_int_placement_interior_v_mp_apt_h_01_milo_"),
            new Place("offices", -141.1987f, -620.913f, 168.8205f, Venue.Office, null),
            new Place("offices", -75.8466f, -826.9893f, 243.3859f, Venue.Office, null),
            new Place("offices", -1579.756f, -565.0661f, 108.523f, Venue.Office, null),
            new Place("offices", -1392.667f, -480.4736f, 72.04217f, Venue.Office, null),
            new Place("suite", 976.636f, 70.295f, 115.164f, Venue.Hotel, "vw_casino_penthouse"),
        };

        // Interiors with their own identity (names shown on entry, exact venue type).
        public static readonly Place[] Known =
        {
            new Place("FIB lobby", 105.4557f, -745.4835f, 44.7548f, Venue.Lobby, null),
            new Place("Lifeinvader", -1047.9f, -233.0f, 39.0f, Venue.Office, null),
            new Place("Pillbox Hill Hospital", 307.168f, -590.807f, 43.28f, Venue.Hospital, null),
            new Place("County morgue", 239.75195f, -1360.64965f, 39.53437f, Venue.Morgue, null),
            new Place("Bahama Mamas West", -1388.0013f, -618.41967f, 30.819599f, Venue.Nightclub, null),
            new Place("Union Depository", 2.69689322f, -667.0166f, 16.1306286f, Venue.Lobby, null),
            new Place("Maze Bank Arena", -248.4916f, -2010.509f, 34.5743f, Venue.Arena, null),
            new Place("Nightclub", -1604.664f, -3012.583f, -78.0f, Venue.Nightclub, null),
            new Place("Diamond Casino", 1110.20f, 216.60f, -49.45f, Venue.Casino, null),
            new Place("Diamond penthouse", 976.636f, 70.295f, 115.164f, Venue.Hotel, null),
            new Place("Arcade", 2732.0f, -380.0f, -50.0f, Venue.Bar, null),
            new Place("Recording studio", -1010.22f, -52.21f, -100.0f, Venue.Studio, null),
            new Place("Arcadius Business Center", -141.1987f, -620.913f, 168.8205f, Venue.Office, null),
            new Place("Maze Bank Tower", -75.8466f, -826.9893f, 243.3859f, Venue.Office, null),
            new Place("Lom Bank", -1579.756f, -565.0661f, 108.523f, Venue.Office, null),
            new Place("Maze Bank West", -1392.667f, -480.4736f, 72.04217f, Venue.Office, null),
        };

        // The three heroes' homes: nobody else moves in.
        public static readonly Place[] Homes =
        {
            new Place("Michael's house", -802.3f, 175.0f, 72.8f, Venue.Residence, null),
            new Place("Franklin's house", 7.1f, 538.3f, 176.0f, Venue.Residence, null),
            new Place("Franklin's aunt's house", -14.4f, -1441.2f, 31.1f, Venue.Residence, null),
            new Place("Trevor's trailer", 1973.5f, 3815.8f, 33.4f, Venue.Residence, null),
            new Place("Floyd's apartment", -1150.7f, -1520.7f, 10.6f, Venue.Residence, null),
        };

        public static bool NearHome(float x, float y, float z)
        {
            foreach (Place p in Homes)
            {
                float dx = p.X - x, dy = p.Y - y, dz = p.Z - z;
                if (dx * dx + dy * dy + dz * dz < 35f * 35f) return true;
            }
            return false;
        }

        // ================================================================== venue type
        // Map blip first (the game itself says what is there), then furniture actually present in the room.
        public static Venue Classify(Features f)
        {
            switch (f.BlipSprite)
            {
                case 52: case 73: case 71: case 75: return Venue.Shop;     // convenience store, clothing, hairdresser, tattoo
                case 110: case 72: return Venue.Unknown;                   // Ammu-Nation, Los Santos Customs: the game handles them
                case 121: return Venue.StripClub;
                case 61: return Venue.Hospital;
                case 93: return Venue.Bar;
            }
            if (f.Casino >= 3) return Venue.Casino;
            if (f.Medical >= 2) return Venue.Hospital;
            if (f.StripScenario) return Venue.StripClub;
            if (f.Bed >= 1 && (f.Kitchen >= 1 || f.Seats >= 2)) return Venue.Residence;
            if (f.ComputerScenario || f.Office >= 4) return Venue.Office;
            if (f.BarScenario || f.Bar >= 3) return Venue.Bar;
            if (f.Kitchen >= 2 && f.Seats >= 6) return Venue.Restaurant;
            if (f.Shop >= 4) return Venue.Shop;
            if (f.Seats >= 10) return Venue.Restaurant;
            return Venue.Unknown;
        }

        public static string VenueName(Venue v)
        {
            switch (v)
            {
                case Venue.Residence: return "residence";
                case Venue.Hotel: return "hotel";
                case Venue.Office: return "offices";
                case Venue.Lobby: return "lobby";
                case Venue.Bar: return "bar";
                case Venue.Nightclub: return "nightclub";
                case Venue.StripClub: return "strip club";
                case Venue.Casino: return "casino";
                case Venue.Restaurant: return "restaurant";
                case Venue.Shop: return "shop";
                case Venue.Hospital: return "hospital";
                case Venue.Morgue: return "morgue";
                case Venue.Arena: return "arena";
                case Venue.Studio: return "studio";
                case Venue.Industrial: return "warehouse";
                default: return "batiment";
            }
        }

        // ================================================================== affluence
        // Share of capacity occupied by hour (0-23). California: bars stop serving at 2 a.m., no smoking indoors.
        private static readonly float[] BarCurve = { .62f, .50f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, .08f, .22f, .20f, .12f, .12f, .20f, .35f, .45f, .52f, .60f, .70f, .80f, .75f };
        private static readonly float[] ClubCurve = { .90f, .95f, .70f, .40f, .10f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, .30f, .60f };
        private static readonly float[] StripCurve = { .80f, .70f, .40f, .20f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, .15f, .18f, .18f, .20f, .25f, .30f, .40f, .50f, .60f, .70f, .80f, .85f };
        private static readonly float[] FoodCurve = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, .15f, .35f, .30f, .20f, .45f, .90f, .75f, .35f, .20f, .20f, .35f, .70f, .95f, .85f, .55f, .25f, 0f };
        private static readonly float[] CasinoCurve = { .70f, .60f, .45f, .30f, .20f, .15f, .12f, .12f, .15f, .20f, .25f, .30f, .35f, .35f, .35f, .40f, .45f, .50f, .60f, .70f, .80f, .85f, .85f, .80f };
        private static readonly float[] ShopCurve = { .05f, .03f, .02f, .02f, .02f, .03f, .08f, .20f, .30f, .35f, .40f, .50f, .60f, .55f, .45f, .45f, .55f, .70f, .75f, .60f, .45f, .35f, .20f, .10f };
        private static readonly float[] OfficeCurve = { 0f, 0f, 0f, 0f, 0f, 0f, .02f, .25f, .75f, .90f, .92f, .85f, .55f, .70f, .90f, .90f, .85f, .70f, .35f, .15f, .05f, .02f, 0f, 0f };
        private static readonly float[] LobbyCurve = { .02f, .02f, .02f, .02f, .02f, .02f, .05f, .30f, .70f, .80f, .75f, .70f, .60f, .70f, .75f, .70f, .60f, .45f, .20f, .08f, .05f, .03f, .02f, .02f };
        private static readonly float[] HospitalCurve = { .55f, .50f, .45f, .42f, .40f, .42f, .50f, .60f, .70f, .80f, .88f, .92f, .92f, .92f, .90f, .90f, .90f, .88f, .88f, .85f, .80f, .75f, .68f, .60f };
        private static readonly float[] StudioCurve = { .40f, .35f, .30f, .20f, .10f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, .10f, .20f, .25f, .30f, .30f, .30f, .35f, .40f, .45f, .50f, .50f, .45f };

        private static float[] Curve(Venue v)
        {
            switch (v)
            {
                case Venue.Bar: return BarCurve;
                case Venue.Nightclub: return ClubCurve;
                case Venue.StripClub: return StripCurve;
                case Venue.Restaurant: return FoodCurve;
                case Venue.Casino: return CasinoCurve;
                case Venue.Shop: return ShopCurve;
                case Venue.Office: return OfficeCurve;
                case Venue.Lobby: return LobbyCurve;
                case Venue.Hospital: return HospitalCurve;
                case Venue.Studio: return StudioCurve;
                default: return null;
            }
        }

        // dayOfWeek: 0 = Sunday ... 6 = Saturday.
        public static float Occupancy(Venue v, int hour, int minute, int dayOfWeek)
        {
            if (v == Venue.Arena) return .05f;
            float[] c = Curve(v);
            if (c == null) return 0f;
            hour = Wrap(hour);
            float a = c[hour], b = c[(hour + 1) % 24];
            if (a == 0f) return 0f;   // closed at this hour: no ghost customers before opening
            float occ = a + (b - a) * Clamp(minute / 60f, 0f, 1f);
            // Friday/Saturday nights (and the small hours after them) are much busier.
            bool lateWeekend = (dayOfWeek == 5 || dayOfWeek == 6) && hour >= 18 || (dayOfWeek == 6 || dayOfWeek == 0) && hour < 5;
            bool weekend = dayOfWeek == 0 || dayOfWeek == 6;
            switch (v)
            {
                case Venue.Bar: case Venue.Nightclub: case Venue.StripClub: case Venue.Casino:
                    if (lateWeekend) occ *= 1.35f;
                    break;
                case Venue.Restaurant:
                    if (weekend && hour >= 10 && hour <= 13) occ = Math.Max(occ, .8f) * 1.15f;
                    else if (lateWeekend) occ *= 1.2f;
                    break;
                case Venue.Office: if (weekend) occ *= .08f; break;
                case Venue.Lobby: if (weekend) occ *= .2f; break;
                case Venue.Shop: if (weekend) occ *= 1.1f; break;
            }
            return Clamp(occ, 0f, 1f);
        }

        public static bool IsOpen(Venue v, int hour)
        {
            if (v == Venue.Casino || v == Venue.Hospital || v == Venue.Morgue) return true;
            float[] c = Curve(v);
            return c != null && c[Wrap(hour)] > 0f;
        }

        // Closed now but open one or two hours ago: the cleaning shift.
        public static bool JustClosed(Venue v, int hour)
        {
            return !IsOpen(v, hour) && (IsOpen(v, hour - 1) || IsOpen(v, hour - 2));
        }

        // People the room can take, from what the survey found.
        public static int Capacity(Venue v, int spots, int seats)
        {
            float raw = spots * .8f + seats;
            int cap;
            switch (v)
            {
                case Venue.Bar: cap = 40; break;
                case Venue.Nightclub: cap = 80; break;
                case Venue.StripClub: cap = 40; break;
                case Venue.Restaurant: cap = 50; break;
                case Venue.Casino: cap = 80; break;
                case Venue.Shop: cap = 8; break;
                case Venue.Office: cap = 25; break;
                case Venue.Lobby: cap = 15; break;
                case Venue.Hospital: cap = 35; break;
                case Venue.Morgue: cap = 4; break;
                case Venue.Arena: cap = 60; break;
                case Venue.Studio: cap = 10; break;
                case Venue.Residence: cap = 4; break;
                case Venue.Hotel: cap = 3; break;
                default: cap = 10; break;
            }
            return Math.Max(2, Math.Min(cap, (int)Math.Round(raw)));
        }

        // Customers wanted right now, after staff, inside the frame-rate budget.
        public static int TargetCustomers(int capacity, float occupancy, float density, int maxPeds, int staff)
        {
            int want = (int)Math.Round(capacity * occupancy * density);
            return Math.Max(0, Math.Min(want, maxPeds - staff));
        }

        // ================================================================== staff
        // Realistic ratios: 1 bartender per ~25 drinkers, 1 waiter per ~12 diners, 1 cook per ~15 covers,
        // 1 nurse per 4 emergency patients, 1 doctor per 10.
        public static List<Role> Staff(Venue v, int hour, int expectedGuests, int budget)
        {
            List<Role> r = new List<Role>();
            hour = Wrap(hour);
            bool open = IsOpen(v, hour), closing = JustClosed(v, hour);
            int g = Math.Max(0, expectedGuests);
            switch (v)
            {
                case Venue.Bar:
                    if (open)
                    {
                        Add(r, Role.Bartender, Math.Max(1, (g + 24) / 25));
                        if (g > 20) r.Add(Role.Waiter);
                        if (hour >= 21 || hour < 2) r.Add(Role.Security);
                    }
                    else if (closing) r.Add(Role.Cleaner);
                    break;
                case Venue.Nightclub:
                    if (open) { Add(r, Role.Bartender, Math.Max(1, Math.Min(3, (g + 24) / 25))); Add(r, Role.Security, g > 30 ? 2 : 1); }
                    else if (closing) r.Add(Role.Cleaner);
                    break;
                case Venue.StripClub:
                    if (open) { r.Add(Role.Bartender); Add(r, Role.Security, g > 20 ? 2 : 1); }
                    else if (closing) r.Add(Role.Cleaner);
                    break;
                case Venue.Restaurant:
                    if (open)
                    {
                        Add(r, Role.Cook, Math.Max(1, (g + 14) / 15));
                        Add(r, Role.Waiter, Math.Max(1, (g + 11) / 12));
                        if (g > 15) r.Add(Role.Receptionist);
                        if (g > 25) r.Add(Role.Cleaner);
                    }
                    else if (closing) { r.Add(Role.Cleaner); r.Add(Role.Cook); }
                    break;
                case Venue.Casino:
                    Add(r, Role.Security, g > 30 ? 3 : 2); r.Add(Role.Bartender); r.Add(Role.Receptionist);
                    if (hour >= 3 && hour < 7) r.Add(Role.Cleaner);
                    break;
                case Venue.Office:
                    r.Add(Role.Security);
                    if (hour >= 8 && hour < 18) r.Add(Role.Receptionist);
                    if (hour >= 19 && hour < 23) r.Add(Role.Cleaner);
                    break;
                case Venue.Lobby:
                    Add(r, Role.Security, 2);
                    if (hour >= 8 && hour < 18) r.Add(Role.Receptionist);
                    break;
                case Venue.Hospital:
                    Add(r, Role.Nurse, Math.Max(1, (g + 3) / 4));
                    Add(r, Role.Doctor, Math.Max(1, (g + 9) / 10));
                    r.Add(Role.Receptionist); r.Add(Role.Security);
                    if (hour < 6 || hour >= 22) r.Add(Role.Cleaner);
                    break;
                case Venue.Morgue:
                    Add(r, Role.Coroner, hour >= 8 && hour < 18 ? 2 : 1);
                    break;
                case Venue.Studio:
                    if (open) r.Add(Role.Worker);
                    break;
                case Venue.Hotel:
                    if (hour >= 10 && hour < 14) r.Add(Role.Cleaner);
                    break;
                case Venue.Arena:
                    Add(r, Role.Security, 2);
                    break;
            }
            int cap = Math.Max(0, budget);
            if (r.Count > cap) r.RemoveRange(cap, r.Count - cap);
            return r;
        }

        private static void Add(List<Role> r, Role role, int n) { for (int i = 0; i < n; i++) r.Add(role); }

        public static bool IsStaff(Role r) { return r != Role.Customer && r != Role.Resident && r != Role.Patient && r != Role.Guest; }

        // ================================================================== visits
        // Mean stay in game minutes (1 game minute = 2 real seconds).
        public static float MeanStayMin(Venue v, int hour)
        {
            switch (v)
            {
                case Venue.Bar: return 75f;
                case Venue.Nightclub: return 130f;
                case Venue.StripClub: return 90f;
                case Venue.Restaurant: return hour >= 17 ? 75f : 45f;
                case Venue.Casino: return 100f;
                case Venue.Shop: return 10f;
                case Venue.Office: return 300f;
                case Venue.Lobby: return 15f;
                case Venue.Hospital: return 150f;   // waiting in the emergency room
                case Venue.Arena: return 120f;
                case Venue.Studio: return 120f;
                default: return 30f;
            }
        }

        // Log-normal stay (most people near the mean, a few linger much longer). u1,u2 uniform in (0,1).
        public static float StayMin(Venue v, int hour, double u1, double u2)
        {
            double z = Math.Sqrt(-2.0 * Math.Log(Math.Max(1e-9, u1))) * Math.Cos(2.0 * Math.PI * u2);
            const double sigma = .45;
            double mean = MeanStayMin(v, hour);
            double m = mean * Math.Exp(-sigma * sigma / 2.0 + sigma * z);
            return (float)Math.Max(mean * .25, Math.Min(mean * 3.0, m));
        }

        // Little's law (L = lambda x W): arrivals needed to keep `target` people inside, as the chance that
        // a group walks in during dtGameMin. Below 70 % of the target the door gets busier.
        public static double ArrivalChance(int target, int present, float meanStayMin, float dtGameMin, float meanGroup)
        {
            if (target <= 0 || present >= target) return 0.0;
            double lambda = target / Math.Max(1.0, meanStayMin) / Math.Max(1.0, meanGroup);
            if (present < target * .7) lambda *= 2.5;
            return Math.Min(.9, 1.0 - Math.Exp(-lambda * dtGameMin));
        }

        public static int GroupSize(Venue v, double u)
        {
            switch (v)
            {
                case Venue.Restaurant: return u < .25 ? 1 : u < .70 ? 2 : u < .85 ? 3 : 4;
                case Venue.Bar: return u < .35 ? 1 : u < .75 ? 2 : u < .90 ? 3 : 4;
                case Venue.Nightclub: return u < .15 ? 1 : u < .50 ? 2 : u < .75 ? 3 : 4;
                case Venue.StripClub: return u < .55 ? 1 : u < .85 ? 2 : 3;
                case Venue.Casino: return u < .45 ? 1 : u < .90 ? 2 : 3;
                case Venue.Arena: return u < .30 ? 1 : u < .70 ? 2 : 3;
                default: return 1;
            }
        }

        public static float MeanGroup(Venue v)
        {
            switch (v)
            {
                case Venue.Restaurant: return 2.2f;
                case Venue.Bar: return 2.0f;
                case Venue.Nightclub: return 2.6f;
                case Venue.StripClub: return 1.6f;
                case Venue.Casino: return 1.65f;
                case Venue.Arena: return 1.9f;
                default: return 1f;
            }
        }

        // ================================================================== activities
        public static Activity CustomerActivity(Venue v, bool seatFree, bool inGroup, double u)
        {
            switch (v)
            {
                case Venue.Restaurant: return seatFree ? Activity.Seat : Activity.Wait;
                case Venue.Bar:
                    if (seatFree && u < .45) return Activity.Seat;
                    return inGroup || u > .80 ? Activity.Chat : Activity.Drink;
                case Venue.Nightclub:
                    if (u < .55) return Activity.Dance;
                    return inGroup && u > .80 ? Activity.Chat : Activity.Drink;
                case Venue.StripClub:
                    if (u < .60) return seatFree && u < .3 ? Activity.Seat : Activity.Watch;
                    return u < .90 ? Activity.Drink : Activity.Chat;
                case Venue.Casino:
                    if (seatFree && u < .30) return Activity.Seat;
                    if (u < .55) return Activity.Wander;
                    if (u < .75) return Activity.Drink;
                    return inGroup ? Activity.Chat : Activity.Phone;
                case Venue.Shop: return u < .8 ? Activity.Browse : Activity.Phone;
                case Venue.Office:
                    if (seatFree && u < .85) return Activity.Seat;
                    if (u < .6) return Activity.Work;
                    return u < .8 ? Activity.Chat : Activity.Phone;
                case Venue.Lobby: return u < .6 ? Activity.Wait : Activity.Phone;
                case Venue.Hospital: return seatFree && u < .7 ? Activity.Seat : (u < .85 ? Activity.Wait : Activity.Phone);
                case Venue.Arena: return u < .6 ? Activity.Wander : Activity.Drink;
                case Venue.Studio: return u < .5 ? Activity.Work : Activity.Chat;
                case Venue.Residence:
                case Venue.Hotel:
                    if (seatFree && u < .4) return Activity.Seat;
                    return u < .7 ? Activity.Phone : (u < .85 ? Activity.Wander : Activity.Drink);
                default: return Activity.Wander;
            }
        }

        public static Activity StaffActivity(Role r)
        {
            switch (r)
            {
                case Role.Bartender: return Activity.Tend;
                case Role.Waiter: return Activity.Serve;
                case Role.Cook: return Activity.Cook;
                case Role.Cleaner: return Activity.Clean;
                case Role.Security: return Activity.Guard;
                case Role.Receptionist: return Activity.Tend;
                case Role.Worker: return Activity.Work;
                case Role.Doctor: case Role.Nurse: case Role.Coroner: return Activity.Medic;
                default: return Activity.Wander;
            }
        }

        // GTA scenario played for an activity (null = handled by a walking task or an animation).
        public static string Scenario(Activity a, Venue v, Role r, bool female)
        {
            switch (a)
            {
                case Activity.Drink: return "WORLD_HUMAN_DRINKING";
                case Activity.Chat: return "WORLD_HUMAN_HANG_OUT_STREET";
                case Activity.Phone: return "WORLD_HUMAN_STAND_MOBILE";
                case Activity.Watch: return "WORLD_HUMAN_STRIP_WATCH_STAND";
                case Activity.Browse: return "WORLD_HUMAN_WINDOW_SHOP_BROWSE";
                case Activity.Wait: return "WORLD_HUMAN_STAND_IMPATIENT";
                case Activity.Work: return "WORLD_HUMAN_CLIPBOARD";
                case Activity.Clean: return female ? "WORLD_HUMAN_MAID_CLEAN" : "WORLD_HUMAN_JANITOR";
                case Activity.Guard: return "WORLD_HUMAN_GUARD_STAND";
                case Activity.Cook: return "PROP_HUMAN_BBQ";
                case Activity.Tend: return "WORLD_HUMAN_STAND_IMPATIENT_UPRIGHT";
                case Activity.Dance: return "WORLD_HUMAN_PARTYING";
                case Activity.Medic:
                    return r == Role.Coroner ? "CODE_HUMAN_MEDIC_TEND_TO_DEAD" : (r == Role.Doctor ? "CODE_HUMAN_MEDIC_TIME_OF_DEATH" : "WORLD_HUMAN_CLIPBOARD");
                case Activity.Seat:
                    switch (v)
                    {
                        case Venue.Restaurant: return "PROP_HUMAN_SEAT_CHAIR_FOOD";
                        case Venue.Bar: case Venue.Nightclub: case Venue.StripClub: case Venue.Casino: return "PROP_HUMAN_SEAT_CHAIR_DRINK";
                        case Venue.Office: case Venue.Studio: return "PROP_HUMAN_SEAT_COMPUTER";
                        case Venue.Residence: case Venue.Hotel: return "PROP_HUMAN_SEAT_ARMCHAIR";
                        default: return "PROP_HUMAN_SEAT_CHAIR_UPRIGHT";
                    }
                default: return null;
            }
        }

        // ================================================================== panic
        // How one person reacts. Staff rarely film; whoever is aimed at mostly raises their hands.
        public static Panic React(Threat t, Role r, bool aimedAtMe, double u)
        {
            if (t == Threat.None) return Panic.Wary;
            if (aimedAtMe) return u < .55 ? Panic.HandsUp : u < .80 ? Panic.Cower : u < .95 ? Panic.Flee : Panic.Freeze;
            bool staff = IsStaff(r);
            switch (t)
            {
                case Threat.Gunfire:
                    return u < .62 ? Panic.Flee : u < .87 ? Panic.Cower : u < .92 ? Panic.Freeze : (staff ? Panic.Cower : Panic.Film);
                case Threat.Assault:
                    return u < .45 ? Panic.Flee : u < .65 ? (staff ? Panic.Wary : Panic.Film) : u < .75 ? Panic.Cower : Panic.Wary;
                default: // Brandish
                    return u < .30 ? Panic.Flee : u < .45 ? (staff ? Panic.Wary : Panic.Film) : u < .50 ? Panic.Cower : Panic.Wary;
            }
        }

        // Somebody inside calls 911. Delay = finding the phone, getting through, explaining.
        public static bool WillCall(Threat t, double u)
        {
            switch (t)
            {
                case Threat.Gunfire: return u < .95;
                case Threat.AimedAt: return u < .85;
                case Threat.Assault: return u < .70;
                case Threat.Brandish: return u < .35;
                default: return false;
            }
        }

        public static int CallDelayMs(Threat t, double u)
        {
            int lo = t == Threat.Gunfire ? 15000 : 25000, hi = t == Threat.Gunfire ? 35000 : 60000;
            return lo + (int)((hi - lo) * Clamp((float)u, 0f, 1f));
        }

        public static int StarsForCall(Threat t) { return t == Threat.Gunfire ? 2 : (t == Threat.None ? 0 : 1); }

        // ================================================================== police inside
        public static int EntryTeam(int stars) { return stars <= 0 ? 0 : stars == 1 ? 2 : stars == 2 ? 3 : stars == 3 ? 4 : 6; }

        public static bool Swat(int stars) { return stars >= 4; }

        // Officers must reach the door, stack up and go in. SWAT stages first.
        public static int EntryDelayMs(float copDistToDoor, int stars, double u)
        {
            float travel = Math.Max(0f, copDistToDoor) / 3.5f * 1000f;
            float stack = Swat(stars) ? 35000f + 25000f * (float)u : 4000f + 6000f * (float)u;
            return (int)(travel + stack);
        }

        public static int Perimeter(int stars) { return stars >= 3 ? 2 : (stars == 2 ? 1 : 0); }

        public static bool CoverBackExit(int stars) { return stars >= 3; }

        // 0 = in plain view, 1 = very well hidden.
        public static float Concealment(bool seenFromEntrance, bool seenFromHall, float distFromEntrance, bool backOfHouse)
        {
            float c = (seenFromEntrance ? 0f : .45f) + (seenFromHall ? 0f : .25f) + Math.Min(.2f, Math.Max(0f, distFromEntrance) / 60f) + (backOfHouse ? .1f : 0f);
            return Clamp(c, 0f, 1f);
        }

        // Blending into a crowd: 0 = alone or running, .8 = lost in a dense crowd while standing.
        public static float CrowdCover(int peopleWithin4m, bool walking, bool sprinting, bool weaponOut)
        {
            if (sprinting || weaponOut || peopleWithin4m <= 0) return 0f;
            float c = Clamp(peopleWithin4m / 10f, 0f, .8f);
            return walking ? c * .85f : c;
        }

        // Who tells the officers where you went. People who stayed calm talk; those who ran away rarely.
        public static bool WitnessTalks(Role r, bool fled, double u)
        {
            if (fled) return u < .15;
            return u < (IsStaff(r) ? .75 : .45);
        }

        // Order to clear rooms: from the tip if a witness gave one, else from the door inward.
        public static int[] SearchOrder(float[] distEntrance, float[] distTip, bool hasTip)
        {
            int n = distEntrance.Length;
            int[] idx = new int[n];
            float[] key = new float[n];
            for (int i = 0; i < n; i++) { idx[i] = i; key[i] = hasTip ? distTip[i] : distEntrance[i]; }
            Array.Sort(key, idx);
            return idx;
        }

        // ================================================================== building doors
        public static ZoneClass ClassOfZone(string code)
        {
            switch ((code ?? "").ToUpperInvariant())
            {
                case "BEACH": case "VESP": case "DELBE": case "DELPE": case "VCANA": case "PBLUFF": case "CHU": return ZoneClass.Beach;
                case "ROCKF": case "RICHM": case "RGLEN": case "BHAMCA": case "GOLF": case "MORN": case "CHIL": case "WVINE": case "TONGVAH": return ZoneClass.Upscale;
                case "DOWNT": case "PBOX": case "LEGSQU": case "TEXTI": return ZoneClass.Business;
                case "DTVINE": case "VINE": return ZoneClass.Tourist;
                case "ALTA": case "KOREAT": case "HAWICK": case "BURTON": case "SKID": return ZoneClass.Midtown;
                case "DAVIS": case "STRAW": case "CHAMH": case "RANCHO": case "MIRR": case "EAST_V": case "LMESA": case "MURRI": case "EBURO": case "HARMO": case "SANDY": case "PALETO": return ZoneClass.Working;
                default: return ZoneClass.None;   // port, industrial zone, airport, countryside: no invented door
            }
        }

        // Hash of the 30 m cell: every door of the same building gets the same address and interior.
        public static uint Seed(float x, float y)
        {
            int cx = (int)Math.Floor(x / 30f), cy = (int)Math.Floor(y / 30f);
            uint h = 2166136261u;
            unchecked
            {
                h = (h ^ (uint)cx) * 16777619u;
                h = (h ^ (uint)cy) * 16777619u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            }
            return h;
        }

        public static float Unit(uint seed, int salt)
        {
            uint h;
            unchecked { h = (seed ^ ((uint)salt * 0x9E3779B9u)) * 0x85EBCA6Bu; h ^= h >> 16; h *= 0xC2B2AE35u; h ^= h >> 13; }
            return (h % 10000u) / 10000f;
        }

        // Which interior sits behind this facade. Low walls, sheds and industrial areas get no door.
        public static DoorPlan PlanDoor(ZoneClass z, float heightM, uint seed)
        {
            if (z == ZoneClass.None || heightM < 5f) return new DoorPlan(Template.None, Venue.Unknown);
            float u = Unit(seed, 1);
            int pick4 = (int)(Unit(seed, 2) * 4f);
            Template office = (Template)((int)Template.OfficeArcadius + Math.Min(3, pick4));
            switch (z)
            {
                case ZoneClass.Business:
                    if (heightM > 40f) return u < .75f ? new DoorPlan(office, Venue.Office) : new DoorPlan(Template.Integrity, Venue.Residence);
                    if (heightM > 12f) return u < .5f ? new DoorPlan(office, Venue.Office) : new DoorPlan(Template.Apartment, Venue.Residence);
                    return new DoorPlan(u < .5f ? Template.Studio : Template.Apartment, Venue.Residence);
                case ZoneClass.Beach:
                    if (heightM > 25f) return new DoorPlan(u < .45f ? Template.DelPerroHeights : u < .80f ? Template.HighLife : Template.Integrity, Venue.Residence);
                    return new DoorPlan(u < .60f ? Template.Apartment : u < .85f ? Template.Studio : Template.DelPerroHeights, Venue.Residence);
                case ZoneClass.Upscale:
                    if (heightM > 25f) return new DoorPlan(u < .4f ? Template.Integrity : u < .75f ? Template.HighLife : Template.DelPerroHeights, Venue.Residence);
                    return new DoorPlan(u < .5f ? Template.Apartment : u < .8f ? Template.HighLife : Template.Integrity, Venue.Residence);
                case ZoneClass.Tourist:
                    if (heightM > 20f)
                        return u < .15f ? new DoorPlan(Template.Penthouse, Venue.Hotel) : u < .55f ? new DoorPlan(Template.HighLife, Venue.Hotel) : new DoorPlan(Template.Apartment, Venue.Hotel);
                    return new DoorPlan(u < .5f ? Template.Apartment : Template.Studio, Venue.Residence);
                case ZoneClass.Midtown:
                    if (heightM > 25f) return u < .35f ? new DoorPlan(office, Venue.Office) : new DoorPlan(u < .7f ? Template.Integrity : Template.DelPerroHeights, Venue.Residence);
                    return new DoorPlan(u < .55f ? Template.Apartment : Template.Studio, Venue.Residence);
                default: // Working
                    return new DoorPlan(u < .65f ? Template.Studio : Template.Apartment, Venue.Residence);
            }
        }

        public static string Address(uint seed, string street, Venue v)
        {
            int number = 100 + (int)(seed % 4900u) * 2 + (int)((seed >> 3) & 1u);
            string s = number + " " + (string.IsNullOrEmpty(street) ? "street" : street);
            if (v == Venue.Office) return s + ", floor " + (2 + (int)((seed >> 9) % 38u));
            if (v == Venue.Hotel) return s + ", room " + (100 * (1 + (int)((seed >> 9) % 20u)) + 1 + (int)((seed >> 14) % 30u));
            return s + ", apt " + (1 + (int)((seed >> 9) % 48u));
        }

        // Household of the address and how many of them are up and about at this hour.
        public static int HouseholdSize(uint seed) { float u = Unit(seed, 7); return u < .30f ? 1 : u < .62f ? 2 : u < .85f ? 3 : 4; }

        public static int ResidentsAwake(uint seed, int hour, int dayOfWeek)
        {
            int n = HouseholdSize(seed), awake = 0;
            hour = Wrap(hour);
            bool weekday = dayOfWeek >= 1 && dayOfWeek <= 5;
            for (int i = 0; i < n; i++)
            {
                bool works = Unit(seed, 20 + i) < .7f;
                bool nightOwl = Unit(seed, 40 + i) < .12f;
                bool asleep = hour < 7 && !nightOwl || hour == 23 && Unit(seed, 60 + i) < .5f;
                bool atWork = works && weekday && hour >= 8 && hour < 18;
                if (!asleep && !atWork) awake++;
            }
            return awake;
        }

        // A real wall in front of you: vertical surface, close, still a wall at head height, tall enough.
        public static bool IsFacade(float normalZ, float hitDist, bool wallAtHead, float heightM)
        {
            return Math.Abs(normalZ) < .35f && hitDist < 1.4f && wallAtHead && heightM >= 5f;
        }
    }
}
