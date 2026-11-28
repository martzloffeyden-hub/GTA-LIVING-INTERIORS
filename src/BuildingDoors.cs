using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace LivingInteriors
{
    // The building you went into and how to get out of it.
    public sealed class DoorCtx
    {
        public Template Template; public Venue Venue; public uint Seed;
        public int TemplateId, EnteredAt, Stars;
        public string Address, Street, BackStreet;
        public Vector3 ExtPos, BackPos, InPos, InBack, WarmPos;
        public float ExtHeading, BackHeading, CopDist;
        public bool HasBack, InBackReady, PoliceSaw, SceneLoading;
    }

    public sealed class Facade
    {
        public uint Seed; public DoorPlan Plan; public float Height; public bool Real;
        public Vector3 Hit, Normal; public string Address;
    }

    // Facades of homes, hotels and office towers become doors. Behind them: real interiors of the game
    // (apartments with a view of the city, office floors, a hotel suite), kept warm in memory while you walk
    // up to the door so going in takes a door's time, not a loading screen.
    public sealed partial class InteriorsScript
    {
        private DoorCtx door;
        private Facade facing;
        private readonly Dictionary<uint, Facade> facades = new Dictionary<uint, Facade>();
        private readonly int[] templateIds = new int[InteriorRules.Templates.Length];
        private readonly int[] templateCheckedAt = new int[InteriorRules.Templates.Length];
        private int pinned, nextDoorScan;
        private bool loggedNoTemplate;

        private static bool ContextPressed() { return Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, 51); }

        // =================================================================== every frame: prompts and the E key
        private void DoorFrame(Ped me, int now)
        {
            if (!doorsOn) return;
            // Inside the building you came into (the exit works even if the game is slow to tag the room).
            if (door != null && (interior == door.TemplateId || me.Position.DistanceTo(door.InPos) < 60f))
            {
                if (survey != null && survey.Ready && survey.Interior == door.TemplateId && !door.InBackReady && backExits && door.HasBack) PickBackDoor();
                float zf = Math.Abs(me.Position.Z - door.InPos.Z);
                if (Flat(me.Position, door.InPos) < 1.6f && zf < 2f)
                {
                    WarmExit(door.ExtPos);
                    GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Exit: " + door.Street);
                    if (ContextPressed()) ExitBuilding(me, false, now);
                }
                else if (door.InBackReady && Flat(me.Position, door.InBack) < 1.6f && Math.Abs(me.Position.Z - door.InBack.Z) < 2f)
                {
                    WarmExit(door.BackPos);
                    GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Service exit: " + door.BackStreet);
                    if (ContextPressed()) ExitBuilding(me, true, now);
                }
                else if (door.SceneLoading && Flat(me.Position, door.InPos) > 5f && (!door.InBackReady || Flat(me.Position, door.InBack) > 5f)) StopWarm();
                return;
            }
            Facade f = facing;
            if (f == null || interior != 0 || me.IsInVehicle()) return;
            if (Flat(me.Position, f.Hit) > 1.7f) { facing = null; return; }
            if (f.Address == null) f.Address = InteriorRules.Address(f.Seed, Street(f.Hit), f.Plan.Venue);
            string what = f.Plan.Venue == Venue.Office ? "offices" : f.Plan.Venue == Venue.Hotel ? "hotel" : InteriorRules.Templates[(int)f.Plan.Template].Name;
            GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Enter: " + f.Address + " (" + what + ")");
            if (ContextPressed()) EnterBuilding(me, f, now);
        }

        // =================================================================== facade detection
        private void DoorScan(Ped me, int now)
        {
            if (!doorsOn || now < nextDoorScan) return;
            nextDoorScan = now + 200;
            if (door != null && interior != door.TemplateId && me.Position.DistanceTo(door.InPos) > 80f && now - door.EnteredAt > 4000)
            {
                // Died, arrested or teleported away while inside: forget the building.
                Log("DOOR context dropped (left the building another way)");
                StopWarm();
                Unpin();
                door = null;
            }
            if (door != null || interior != 0 || me.IsInVehicle() || me.IsRagdoll || me.IsSwimming || me.IsClimbing || me.IsFalling) { facing = null; return; }
            Vector3 f = me.ForwardVector; f.Z = 0f;
            if (f.Length() < .1f) { facing = null; return; }
            f.Normalize();
            Vector3 eye = me.Position + new Vector3(0f, 0f, .3f);
            RaycastResult r = World.Raycast(eye, eye + f * 1.4f, IntersectFlags.Map, me);
            if (!r.DidHit || r.HitEntity != null) { facing = null; return; }
            Vector3 n = r.SurfaceNormal;
            if (Vector3.Dot(f, -n) < .6f) { facing = null; return; }   // you must face the wall
            RaycastResult head = World.Raycast(eye + new Vector3(0f, 0f, 1.5f), eye + new Vector3(0f, 0f, 1.5f) + f * 1.8f, IntersectFlags.Map, me);
            uint seed = InteriorRules.Seed(r.HitPosition.X, r.HitPosition.Y);
            Facade fc;
            if (!facades.TryGetValue(seed, out fc))
            {
                if (facades.Count > 500) facades.Clear();
                fc = Analyze(r, me, seed);
                facades[seed] = fc;
            }
            float dist = eye.DistanceTo(r.HitPosition);
            if (fc.Real || fc.Plan.Template == Template.None || !InteriorRules.IsFacade(n.Z, dist, head.DidHit, fc.Height)) { facing = null; return; }
            fc.Hit = r.HitPosition; fc.Normal = n;
            facing = fc;
            Warm(fc.Plan.Template);
        }

        private Facade Analyze(RaycastResult r, Ped me, uint seed)
        {
            Facade fc = new Facade();
            fc.Seed = seed;
            Vector3 inside = r.HitPosition - r.SurfaceNormal * 2f;
            RaycastResult top = World.Raycast(new Vector3(inside.X, inside.Y, me.Position.Z + 300f), new Vector3(inside.X, inside.Y, me.Position.Z - 3f), IntersectFlags.Map, me);
            fc.Height = top.DidHit ? top.HitPosition.Z - me.Position.Z : 0f;
            // A real interior right behind the wall: the game's own door is the way in.
            fc.Real = InteriorAt(inside + new Vector3(0f, 0f, 1f)) != 0;
            string zone = Function.Call<string>(Hash.GET_NAME_OF_ZONE, r.HitPosition.X, r.HitPosition.Y, r.HitPosition.Z);
            fc.Plan = Available(InteriorRules.PlanDoor(InteriorRules.ClassOfZone(zone), fc.Height, seed), seed);
            return fc;
        }

        // The planned interior must exist in this game session (Enable All Interiors loads the online maps).
        private DoorPlan Available(DoorPlan plan, uint seed)
        {
            if (plan.Template == Template.None || TemplateId(plan.Template) != 0) return plan;
            Template[] alt = plan.Venue == Venue.Office
                ? new[] { Template.OfficeArcadius, Template.OfficeMazeBank, Template.OfficeLomBank, Template.OfficeMazeWest }
                : new[] { Template.Apartment, Template.Studio, Template.Integrity, Template.DelPerroHeights, Template.HighLife };
            int start = (int)(seed % (uint)alt.Length);
            for (int i = 0; i < alt.Length; i++)
            {
                Template t = alt[(start + i) % alt.Length];
                if (TemplateId(t) != 0) return new DoorPlan(t, plan.Venue);
            }
            if (!loggedNoTemplate) { loggedNoTemplate = true; Log("DOORS no template interior available (online maps not loaded?)"); }
            return new DoorPlan(Template.None, Venue.Unknown);
        }

        private int TemplateId(Template t)
        {
            int i = (int)t;
            if (i < 0 || i >= templateIds.Length) return 0;
            int now = Game.GameTime;
            if (templateIds[i] != 0 || now - templateCheckedAt[i] < 30000 && templateCheckedAt[i] != 0) return templateIds[i];
            templateCheckedAt[i] = now;
            Place p = InteriorRules.Templates[i];
            if (p.Ipl != null && !Function.Call<bool>(Hash.IS_IPL_ACTIVE, p.Ipl)) Function.Call(Hash.REQUEST_IPL, p.Ipl);
            int id = InteriorAt(new Vector3(p.X, p.Y, p.Z));
            if (id != 0 && !Function.Call<bool>(Hash.IS_VALID_INTERIOR, id)) id = 0;
            templateIds[i] = id;
            return id;
        }

        // =================================================================== warm-up (no loading)
        private void Warm(Template t)
        {
            int id = TemplateId(t);
            if (id == 0 || id == pinned) return;
            Unpin();
            Function.Call(Hash.PIN_INTERIOR_IN_MEMORY, id);
            pinned = id;
        }

        private void Unpin()
        {
            if (pinned != 0) Function.Call(Hash.UNPIN_INTERIOR, pinned);
            pinned = 0;
        }

        // Stream the street outside while you stand at the door, so stepping out is instant too.
        private void WarmExit(Vector3 p)
        {
            if (door == null) return;
            if (door.SceneLoading && door.WarmPos.DistanceTo(p) < 5f) return;
            StopWarm();
            Function.Call(Hash.NEW_LOAD_SCENE_START_SPHERE, p.X, p.Y, p.Z, 60f, 0);
            door.SceneLoading = true;
            door.WarmPos = p;
        }

        private void StopWarm()
        {
            if (door != null && door.SceneLoading) { Function.Call(Hash.NEW_LOAD_SCENE_STOP); door.SceneLoading = false; }
        }

        // =================================================================== going in
        private void EnterBuilding(Ped me, Facade f, int now)
        {
            int tid = TemplateId(f.Plan.Template);
            if (tid == 0) return;
            Place tp = InteriorRules.Templates[(int)f.Plan.Template];
            DoorCtx d = new DoorCtx();
            d.Template = f.Plan.Template; d.Venue = f.Plan.Venue; d.Seed = f.Seed; d.TemplateId = tid;
            d.Street = Street(f.Hit);
            d.Address = f.Address ?? InteriorRules.Address(f.Seed, d.Street, f.Plan.Venue);
            Vector3 outN = new Vector3(f.Normal.X, f.Normal.Y, 0f); outN.Normalize();
            d.ExtPos = new Vector3(f.Hit.X, f.Hit.Y, me.Position.Z) + outN * .9f;
            d.ExtHeading = HeadingTo(f.Hit, f.Hit + outN);
            if (backExits) FindBack(f, me, d);
            int stars = Game.Player.Wanted.WantedLevel, phase = PursuitPhase();
            d.Stars = stars;
            d.CopDist = NearestCopDist(me, 200f);
            d.PoliceSaw = stars > 0 && (phase == 1 || phase == -1 && d.CopDist < 120f);

            Fade(true);
            Function.Call(Hash.PIN_INTERIOR_IN_MEMORY, tid);
            pinned = tid;
            for (int w = 0; w < 30 && !Function.Call<bool>(Hash.IS_INTERIOR_READY, tid); w++) Script.Wait(50);
            Vector3 raw = new Vector3(tp.X, tp.Y, tp.Z);
            Vector3 inPos = SafeCoord(raw + new Vector3(0f, 0f, .5f), false, 0);
            if (inPos == Vector3.Zero || InteriorAt(inPos + new Vector3(0f, 0f, .6f)) != tid || inPos.DistanceTo(raw) > 12f) inPos = raw;
            d.InPos = inPos;
            d.EnteredAt = now;
            door = d;
            facing = null;
            me.PositionNoOffset = inPos;
            Vector3 origin = InteriorOrigin(tid);
            me.Heading = Flat(origin, inPos) > 1.5f ? HeadingTo(inPos, origin) : me.Heading;
            Followers(me, inPos);
            Script.Wait(80);
            Fade(false);
            stDoors++;
            Log("DOOR enter " + d.Address + " -> " + d.Template + " (" + d.Venue + ") back=" + d.HasBack + " stars=" + stars + " policeSaw=" + d.PoliceSaw);
        }

        // Through the building to the street behind: cast from far beyond the back wall toward your door.
        private void FindBack(Facade f, Ped me, DoorCtx d)
        {
            Vector3 into = new Vector3(-f.Normal.X, -f.Normal.Y, 0f);
            if (into.Length() < .1f) return;
            into.Normalize();
            Vector3 front = new Vector3(f.Hit.X, f.Hit.Y, me.Position.Z + 1f);
            float[] depths = { 70f, 50f, 35f, 22f, 14f };
            foreach (float depth in depths)
            {
                Vector3 from = front + into * depth;
                RaycastResult b = World.Raycast(from, front + into * .5f, IntersectFlags.Map, me);
                if (!b.DidHit || Flat(b.HitPosition, front) < 5f) continue;
                Vector3 outDir = from - b.HitPosition; outDir.Z = 0f;
                if (outDir.Length() < .1f) continue;
                outDir.Normalize();
                Vector3 cand = b.HitPosition + outDir * 1.1f;
                Vector3 g = SafeCoord(cand, true, 0);
                if (g == Vector3.Zero) g = SafeCoord(cand, false, 0);
                if (g == Vector3.Zero || Flat(g, cand) > 8f || Math.Abs(g.Z - me.Position.Z) > 6f || InteriorAt(g + new Vector3(0f, 0f, 1f)) != 0) continue;
                d.BackPos = g;
                d.BackHeading = HeadingTo(b.HitPosition, b.HitPosition + outDir);
                d.BackStreet = Street(g);
                d.HasBack = true;
                return;
            }
        }

        // The service door: the furthest hidden spot of the interior.
        private void PickBackDoor()
        {
            Spot best = null;
            foreach (Spot sp in survey.Spots)
                if (!sp.Chair && sp.Back && sp.DistDoor >= 6f && (best == null || sp.DistDoor > best.DistDoor)) best = sp;
            if (best == null)
                foreach (Spot sp in survey.Spots)
                    if (!sp.Chair && sp.DistDoor >= 6f && (best == null || sp.DistDoor > best.DistDoor)) best = sp;
            if (best == null) { door.HasBack = false; return; }
            door.InBack = best.Pos;
            door.InBackReady = true;
        }

        // =================================================================== going out
        private void ExitBuilding(Ped me, bool back, int now)
        {
            DoorCtx d = door;
            Vector3 to = back ? d.BackPos : d.ExtPos;
            float h = back ? d.BackHeading : d.ExtHeading;
            Fade(true);
            WarmExit(to);   // already running if you waited at the door: the street is loaded
            for (int w = 0; w < 30 && !Function.Call<bool>(Hash.IS_NEW_LOAD_SCENE_LOADED); w++) Script.Wait(50);
            Function.Call(Hash.REQUEST_COLLISION_AT_COORD, to.X, to.Y, to.Z);
            me.PositionNoOffset = to;
            me.Heading = h;
            Followers(me, to);
            for (int w = 0; w < 20 && !Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, me); w++) Script.Wait(50);
            StopWarm();
            // Officers who saw you go in are waiting at the door (and at the back from 3 stars).
            int stars = Game.Player.Wanted.WantedLevel;
            if (policeInside && stars > 0 && (d.PoliceSaw || hasTip))
            {
                int n = InteriorRules.Perimeter(stars);
                if (n > 0 && (!back || InteriorRules.CoverBackExit(stars))) SpawnPerimeter(to, h, n, stars);
            }
            Script.Wait(60);
            Fade(false);
            Unpin();
            door = null;
            facing = null;
            if (survey != null) EndInterior(me, back ? "service exit" : "exit");
            interior = 0; leftAt = now;
            stDoors++;
            Log("DOOR exit " + (back ? "back to " + d.BackStreet : "front to " + d.Street));
        }

        private void Fade(bool outward)
        {
            if (fadeMs <= 0) return;
            if (outward)
            {
                GTA.UI.Screen.FadeOut(fadeMs);
                for (int w = 0; w < 20 && !GTA.UI.Screen.IsFadedOut; w++) Script.Wait(25);
            }
            else GTA.UI.Screen.FadeIn(fadeMs);
        }

        // Your bodyguards come with you.
        private static void Followers(Ped me, Vector3 to)
        {
            int group = Function.Call<int>(Hash.GET_PLAYER_GROUP, Game.Player);
            OutputArgument a = new OutputArgument(), b = new OutputArgument();
            Function.Call(Hash.GET_GROUP_SIZE, group, a, b);
            int size = b.GetResult<int>();
            for (int i = 0; i < size && i < 7; i++)
            {
                Ped p = Function.Call<Ped>(Hash.GET_PED_AS_GROUP_MEMBER, group, i);
                if (p == null || !p.Exists() || p.IsDead || p.IsInVehicle() || p == me) continue;
                p.PositionNoOffset = to + new Vector3(.8f * (i + 1), 0f, 0f);
            }
        }

        // =================================================================== residents notice you
        private void Greet(Survey s, Ped me, int now)
        {
            if (!s.Template || s.Greeted || !s.Filled) return;
            foreach (Npc n in npcs)
            {
                if (n.Ped == null || !n.Ped.Exists() || n.Ped.Position.DistanceTo(me.Position) > 14f) continue;
                if (!Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, n.Ped, me, 17)) continue;
                s.Greeted = true;
                Function.Call(Hash.TASK_LOOK_AT_ENTITY, n.Ped, me, 8000, 0, 2);
                if (n.Role == Role.Resident || n.Role == Role.Guest)
                {
                    GTA.UI.Screen.ShowSubtitle(RoleName(n.Role) + " : \"" + (n.Role == Role.Guest ? "Uh... did you get the wrong room?" : "Who are you? Get out of my home!") + "\"", 4000);
                    Say(n.Ped, "GENERIC_SHOCKED_HIGH");
                    if (n.Role == Role.Resident)
                    {
                        if (n.Spot != null && n.Spot.Owner == n) n.Spot.Owner = null;
                        n.Spot = null; n.State = NpcState.Panicked; n.Until = now + 60000;
                        n.Ped.Task.ClearAll();
                        Function.Call(Hash.TASK_SMART_FLEE_PED, n.Ped, me, 10f, 20000, false, false);
                        PlanIntrusionCall(n, now);
                    }
                }
                else if (n.Role == Role.Security || n.Role == Role.Receptionist)
                    GTA.UI.Screen.ShowSubtitle(RoleName(n.Role) + " : \"Hello. Do you have an appointment?\"", 3500);
                return;
            }
        }
    }
}
