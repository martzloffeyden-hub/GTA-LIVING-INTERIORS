using System;
using System.Collections.Generic;
using LivingInteriors;

// Console tests of the pure rules (no game needed). Exit code 1 if any check fails.
public static class InteriorTests
{
    private static int pass, fail;

    private static void Check(bool ok, string what)
    {
        if (ok) pass++; else { fail++; Console.WriteLine("FAIL " + what); }
    }

    public static int Main()
    {
        Places(); Classification(); Affluence(); StaffRatios(); Visits(); Activities(); PanicAndCalls(); PoliceInside(); Doors(); Props();
        Console.WriteLine("TESTS " + pass + " ok, " + fail + " failure(s)");
        return fail == 0 ? 0 : 1;
    }

    private static void Places()
    {
        Check(InteriorRules.Templates.Length == 10, "10 template interiors");
        Check(InteriorRules.Templates[(int)Template.Penthouse].Venue == Venue.Hotel, "the penthouse serves as a hotel");
        Check(InteriorRules.Templates[(int)Template.OfficeMazeWest].Venue == Venue.Office, "Maze Bank West = offices");
        Check(InteriorRules.NearHome(-805f, 178f, 72f), "Michael's house protected");
        Check(!InteriorRules.NearHome(-1388f, -618f, 30f), "Bahama Mamas is not a hero's home");
        foreach (Place p in InteriorRules.Known) Check(!string.IsNullOrEmpty(p.Name) && p.Venue != Venue.Unknown, "complete known place " + p.Name);
    }

    private static void Classification()
    {
        Features f = new Features();
        f.BlipSprite = 121; Check(InteriorRules.Classify(f) == Venue.StripClub, "strip club icon");
        f.BlipSprite = 52; Check(InteriorRules.Classify(f) == Venue.Shop, "convenience store icon");
        f.BlipSprite = 110; Check(InteriorRules.Classify(f) == Venue.Unknown, "Ammu-Nation left to the game");
        f = new Features(); f.Casino = 5; Check(InteriorRules.Classify(f) == Venue.Casino, "slot machines = casino");
        f = new Features(); f.Bed = 1; f.Kitchen = 1; Check(InteriorRules.Classify(f) == Venue.Residence, "bed + kitchen = residence");
        f = new Features(); f.ComputerScenario = true; Check(InteriorRules.Classify(f) == Venue.Office, "computer desks = offices");
        f = new Features(); f.BarScenario = true; Check(InteriorRules.Classify(f) == Venue.Bar, "bar stools = bar");
        f = new Features(); f.Kitchen = 3; f.Seats = 12; Check(InteriorRules.Classify(f) == Venue.Restaurant, "kitchen + dining room = restaurant");
        f = new Features(); Check(InteriorRules.Classify(f) == Venue.Unknown, "empty room (tunnel): nothing");
    }

    private static void Affluence()
    {
        Check(InteriorRules.Occupancy(Venue.Bar, 3, 0, 3) == 0f, "bars closed at 3 a.m. (California law 2 a.m.)");
        Check(InteriorRules.Occupancy(Venue.Bar, 22, 0, 3) > .7f, "bar full at 10 p.m.");
        Check(InteriorRules.Occupancy(Venue.Bar, 22, 0, 6) > InteriorRules.Occupancy(Venue.Bar, 22, 0, 3), "Saturday night busier than a Wednesday");
        Check(InteriorRules.Occupancy(Venue.Restaurant, 12, 30, 2) > .8f, "lunch rush");
        Check(InteriorRules.Occupancy(Venue.Restaurant, 16, 0, 2) < .3f, "mid-afternoon lull");
        Check(InteriorRules.Occupancy(Venue.Restaurant, 3, 0, 2) == 0f, "restaurant closed at night");
        Check(InteriorRules.Occupancy(Venue.Office, 10, 0, 3) > .85f, "offices full on weekdays");
        Check(InteriorRules.Occupancy(Venue.Office, 10, 0, 0) < .1f, "offices empty on Sunday");
        Check(InteriorRules.Occupancy(Venue.Nightclub, 1, 0, 6) > .9f, "nightclub packed at 1 a.m. on Saturday");
        Check(InteriorRules.Occupancy(Venue.Nightclub, 15, 0, 6) == 0f, "nightclub closed in the afternoon");
        Check(InteriorRules.Occupancy(Venue.Hospital, 4, 0, 2) > .3f, "emergency room open at night");
        Check(InteriorRules.Occupancy(Venue.Residence, 20, 0, 2) == 0f, "no customers in a residence");
        float prev = InteriorRules.Occupancy(Venue.Bar, 20, 0, 2), mid = InteriorRules.Occupancy(Venue.Bar, 20, 30, 2), next = InteriorRules.Occupancy(Venue.Bar, 21, 0, 2);
        Check(mid > prev && mid < next, "crowd level smoothed between two hours");
        Check(InteriorRules.IsOpen(Venue.Casino, 5) && InteriorRules.IsOpen(Venue.Hospital, 4), "casino and hospital 24/7");
        Check(InteriorRules.JustClosed(Venue.Bar, 3) && !InteriorRules.JustClosed(Venue.Bar, 6), "cleaning only just after closing");
        Check(InteriorRules.Capacity(Venue.Bar, 200, 50) == 40, "capacity capped");
        Check(InteriorRules.Capacity(Venue.Bar, 0, 0) == 2, "minimum capacity");
        Check(InteriorRules.TargetCustomers(40, .8f, 1f, 16, 3) == 13, "FPS budget respected (16 NPCs max)");
        Check(InteriorRules.TargetCustomers(10, .5f, 1f, 16, 2) == 5, "target = capacity x crowd level");
    }

    private static void StaffRatios()
    {
        List<Role> s = InteriorRules.Staff(Venue.Restaurant, 12, 30, 20);
        Check(Count(s, Role.Cook) == 2 && Count(s, Role.Waiter) == 3, "restaurant with 30 covers: 2 cooks (1/15), 3 waiters (1/12)");
        Check(s.Contains(Role.Receptionist), "hostess beyond 15 covers");
        s = InteriorRules.Staff(Venue.Bar, 22, 30, 20);
        Check(Count(s, Role.Bartender) == 2 && s.Contains(Role.Security), "bar in the evening: 2 bartenders + bouncer");
        s = InteriorRules.Staff(Venue.Bar, 3, 0, 20);
        Check(s.Count == 1 && s[0] == Role.Cleaner, "bar closed: cleaning only");
        s = InteriorRules.Staff(Venue.Hospital, 12, 20, 20);
        Check(Count(s, Role.Nurse) == 5 && Count(s, Role.Doctor) == 2, "emergency room: 1 nurse per 4, 1 doctor per 10");
        s = InteriorRules.Staff(Venue.Office, 3, 0, 20);
        Check(s.Count == 1 && s[0] == Role.Security, "offices at night: security guard alone");
        s = InteriorRules.Staff(Venue.Restaurant, 12, 60, 3);
        Check(s.Count == 3, "staff limited to the budget");
        Check(InteriorRules.IsStaff(Role.Cook) && !InteriorRules.IsStaff(Role.Customer) && !InteriorRules.IsStaff(Role.Resident), "who is an employee");
    }

    private static int Count(List<Role> l, Role r) { int n = 0; foreach (Role x in l) if (x == r) n++; return n; }

    private static void Visits()
    {
        Check(InteriorRules.MeanStayMin(Venue.Restaurant, 20) > InteriorRules.MeanStayMin(Venue.Restaurant, 12), "dinner longer than lunch");
        Random rng = new Random(4);
        double sum = 0; float lo = float.MaxValue, hi = 0f;
        for (int i = 0; i < 4000; i++)
        {
            float m = InteriorRules.StayMin(Venue.Bar, 21, rng.NextDouble(), rng.NextDouble());
            sum += m; if (m < lo) lo = m; if (m > hi) hi = m;
        }
        double mean = sum / 4000;
        Check(mean > 65 && mean < 85, "mean stay at the bar ~75 min (" + mean.ToString("0") + ")");
        Check(lo >= 75f * .25f - .01f && hi <= 75f * 3f + .01f, "bounded stays");
        Check(InteriorRules.ArrivalChance(10, 10, 60f, 1f, 2f) == 0.0, "full: nobody comes in");
        Check(InteriorRules.ArrivalChance(10, 2, 60f, 1f, 2f) > InteriorRules.ArrivalChance(10, 8, 60f, 1f, 2f), "empty room: the door gets busy");
        Check(InteriorRules.ArrivalChance(0, 0, 60f, 1f, 1f) == 0.0, "closed: no arrivals");
        // Little: at steady state L = lambda W -> lambda = 10/60 per minute for groups of 1.
        double p = InteriorRules.ArrivalChance(10, 9, 60f, 1f, 1f);
        Check(Math.Abs(p - (1 - Math.Exp(-10.0 / 60.0))) < 1e-6, "Little's law respected");
        Check(InteriorRules.GroupSize(Venue.Restaurant, .5) == 2, "people mostly dine in pairs");
        Check(InteriorRules.GroupSize(Venue.Office, .99) == 1, "you go to the office alone");
    }

    private static void Activities()
    {
        Check(InteriorRules.CustomerActivity(Venue.Restaurant, true, true, .9) == Activity.Seat, "at the restaurant you sit down");
        Check(InteriorRules.CustomerActivity(Venue.Restaurant, false, true, .1) == Activity.Wait, "no table: you wait");
        Check(InteriorRules.CustomerActivity(Venue.Nightclub, false, false, .2) == Activity.Dance, "in a nightclub you dance");
        Check(InteriorRules.CustomerActivity(Venue.Shop, false, false, .1) == Activity.Browse, "in a shop you look at the shelves");
        Check(InteriorRules.StaffActivity(Role.Cook) == Activity.Cook && InteriorRules.StaffActivity(Role.Waiter) == Activity.Serve, "metiers");
        Check(InteriorRules.Scenario(Activity.Seat, Venue.Restaurant, Role.Customer, false) == "PROP_HUMAN_SEAT_CHAIR_FOOD", "you eat seated");
        Check(InteriorRules.Scenario(Activity.Clean, Venue.Bar, Role.Cleaner, true) == "WORLD_HUMAN_MAID_CLEAN", "cleaning lady");
        Check(InteriorRules.Scenario(Activity.Serve, Venue.Restaurant, Role.Waiter, false) == null, "the waiter walks (no scenario)");
        foreach (Activity a in Enum.GetValues(typeof(Activity)))
        {
            string s = InteriorRules.Scenario(a, Venue.Bar, Role.Customer, false);
            Check(s == null || s.IndexOf("SMOK", StringComparison.Ordinal) < 0, "never a cigarette indoors (" + a + ")");
        }
    }

    private static void PanicAndCalls()
    {
        Check(InteriorRules.React(Threat.AimedAt, Role.Customer, true, .1) == Panic.HandsUp, "held up: hands up");
        Check(InteriorRules.React(Threat.Gunfire, Role.Customer, false, .1) == Panic.Flee, "gunfire: flee");
        Check(InteriorRules.React(Threat.Gunfire, Role.Cook, false, .99) == Panic.Cower, "staff do not film");
        Check(InteriorRules.React(Threat.Brandish, Role.Customer, false, .9) == Panic.Wary, "visible weapon: most keep watching");
        Random rng = new Random(9); int flee = 0;
        for (int i = 0; i < 5000; i++) if (InteriorRules.React(Threat.Gunfire, Role.Customer, false, rng.NextDouble()) == Panic.Flee) flee++;
        Check(flee > 2900 && flee < 3300, "~62 % flee under gunfire (" + flee + ")");
        Check(InteriorRules.WillCall(Threat.Gunfire, .9) && !InteriorRules.WillCall(Threat.Brandish, .9), "people call 911 for gunfire");
        Check(InteriorRules.CallDelayMs(Threat.Gunfire, 0) == 15000 && InteriorRules.CallDelayMs(Threat.AimedAt, 1) == 60000, "call delays");
        Check(InteriorRules.StarsForCall(Threat.Gunfire) == 2 && InteriorRules.StarsForCall(Threat.AimedAt) == 1, "stars according to the call");
    }

    private static void PoliceInside()
    {
        Check(InteriorRules.EntryTeam(1) == 2 && InteriorRules.EntryTeam(4) == 6, "entry team sizes");
        Check(!InteriorRules.Swat(3) && InteriorRules.Swat(4), "SWAT at 4 stars");
        Check(InteriorRules.EntryDelayMs(35f, 1, 0) == 14000, "35 m on foot + 4 s to take position");
        Check(InteriorRules.EntryDelayMs(0f, 4, 0) >= 35000, "SWAT prepares before going in");
        Check(InteriorRules.Perimeter(1) == 0 && InteriorRules.Perimeter(3) == 2, "perimeter from 2-3 stars");
        Check(!InteriorRules.CoverBackExit(2) && InteriorRules.CoverBackExit(3), "service exit covered at 3 stars");
        Check(InteriorRules.Concealment(true, true, 0f, false) == 0f, "in view: no hiding place");
        Check(InteriorRules.Concealment(false, false, 60f, true) == 1f, "back kitchen out of sight: perfect hiding place");
        Check(InteriorRules.Concealment(false, true, 10f, false) < InteriorRules.Concealment(false, false, 10f, false), "out of sight of the room = better");
        Check(InteriorRules.CrowdCover(12, false, false, false) == .8f, "dense motionless crowd");
        Check(InteriorRules.CrowdCover(12, false, true, false) == 0f, "whoever runs gets noticed");
        Check(InteriorRules.CrowdCover(12, false, false, true) == 0f, "weapon in hand: no camouflage");
        Check(InteriorRules.CrowdCover(5, true, false, false) < InteriorRules.CrowdCover(5, false, false, false), "walking is a little more visible");
        Check(InteriorRules.WitnessTalks(Role.Waiter, false, .7) && !InteriorRules.WitnessTalks(Role.Customer, false, .7), "staff talk more readily");
        Check(!InteriorRules.WitnessTalks(Role.Waiter, true, .5), "those who fled rarely talk");
        int[] o = InteriorRules.SearchOrder(new float[] { 9f, 2f, 5f }, new float[] { 1f, 8f, 4f }, false);
        Check(o[0] == 1 && o[1] == 2 && o[2] == 0, "search from the door");
        o = InteriorRules.SearchOrder(new float[] { 9f, 2f, 5f }, new float[] { 1f, 8f, 4f }, true);
        Check(o[0] == 0, "search from the witness tip");
    }

    private static void Doors()
    {
        Check(InteriorRules.ClassOfZone("DELPE") == ZoneClass.Beach && InteriorRules.ClassOfZone("vesp") == ZoneClass.Beach, "seaside");
        Check(InteriorRules.ClassOfZone("TERMINA") == ZoneClass.None && InteriorRules.ClassOfZone(null) == ZoneClass.None, "no door at the port");
        Check(InteriorRules.Seed(10f, 10f) == InteriorRules.Seed(25f, 5f), "same building = same seed");
        Check(InteriorRules.Seed(10f, 10f) != InteriorRules.Seed(45f, 10f), "neighbouring building = another seed");
        Check(InteriorRules.PlanDoor(ZoneClass.Beach, 3f, 1u).Template == Template.None, "low wall: no door");
        Check(InteriorRules.PlanDoor(ZoneClass.None, 50f, 1u).Template == Template.None, "industrial zone: no door");
        int offices = 0, beachHigh = 0, all = 0;
        for (uint s = 1; s < 3000; s++)
        {
            uint seed = unchecked(s * 2654435761u);
            DoorPlan b = InteriorRules.PlanDoor(ZoneClass.Business, 80f, seed);
            if (b.Venue == Venue.Office) offices++;
            DoorPlan p = InteriorRules.PlanDoor(ZoneClass.Beach, 40f, seed);
            if (p.Template == Template.DelPerroHeights || p.Template == Template.HighLife || p.Template == Template.Integrity) beachHigh++;
            all++;
            Check(InteriorRules.PlanDoor(ZoneClass.Working, 8f, s).Template <= Template.Apartment, "working-class area: studio or apartment");
        }
        Check(offices > all * .65 && offices < all * .85, "downtown towers: ~75 % offices (" + offices + "/" + all + ")");
        Check(beachHigh == all, "beach towers: sea-view apartments");
        DoorPlan same1 = InteriorRules.PlanDoor(ZoneClass.Tourist, 30f, 777u), same2 = InteriorRules.PlanDoor(ZoneClass.Tourist, 30f, 777u);
        Check(same1.Template == same2.Template && same1.Venue == Venue.Hotel, "hotel stable for the same address");
        string a = InteriorRules.Address(12345u, "Magellan Ave", Venue.Residence);
        Check(a.Contains("Magellan Ave") && a.Contains("apt"), "address: " + a);
        Check(InteriorRules.Address(12345u, "Magellan Ave", Venue.Residence) == a, "stable address");
        Check(InteriorRules.Address(9u, "", Venue.Office).Contains("floor"), "office floor");
        int night = 0, day = 0, evening = 0;
        for (uint s = 1; s < 2000; s++)
        {
            night += InteriorRules.ResidentsAwake(s, 3, 3);
            day += InteriorRules.ResidentsAwake(s, 11, 3);
            evening += InteriorRules.ResidentsAwake(s, 20, 3);
        }
        Check(night < evening && day < evening, "more people awake in the evening than at night or during the day");
        Check(InteriorRules.HouseholdSize(5u) >= 1 && InteriorRules.HouseholdSize(5u) <= 4, "household size");
        Check(InteriorRules.IsFacade(.05f, .8f, true, 20f), "valid facade");
        Check(!InteriorRules.IsFacade(.9f, .8f, true, 20f), "floor or roof rejected");
        Check(!InteriorRules.IsFacade(.05f, .8f, false, 20f), "low barrier rejected");
        Check(!InteriorRules.IsFacade(.05f, .8f, true, 3f), "shed rejected");
    }

    private static void Props()
    {
        Check(PropCatalog.Of(-1829764702) == PropKind.Seat, "prop_bar_stool_01 = seat");
        Check(PropCatalog.Of(-41273338) == PropKind.Kitchen, "prop_fridge_01 = kitchen");
        Check(PropCatalog.Of(536071214) == PropKind.Seat, "prop_off_chair_01 = seat");
        Check(PropCatalog.Of(12345) == PropKind.None, "unknown model");
    }
}
