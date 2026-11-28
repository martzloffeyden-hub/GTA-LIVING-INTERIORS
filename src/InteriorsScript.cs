using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

namespace LivingInteriors
{
    // LIVING INTERIORS: every interior of the game (and those Enable All Interiors opens) fills with people who
    // eat, drink, work and chat according to the time; the police search it room by room;
    // the facades of residential and office buildings become doors.
    public sealed partial class InteriorsScript : Script
    {
        private const string IniPath = @"scripts\LivingInteriors.ini";
        private const string LogPath = @"scripts\LivingInteriors.log";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private readonly Random rng = new Random();

        // ---- config
        private bool enabled = true, notify = true;
        private int maxPeds = 16;
        private float density = 1f;
        private bool staffCalls = true, conversations = true, intrusionCalls = false;
        private bool policeInside = true, witnessesOn = true, crowdOn = true;
        private int maxOfficers = 6;
        private bool doorsOn = true, backExits = true;
        private int fadeMs = 250;

        // ---- where the player is
        private int interior, leftAt, interiorSince;
        private Vector3 lastOutsidePos;
        private int lastOutsideAt;
        private Survey survey;
        private int nextFast, nextSlow;
        private readonly Dictionary<int, int> announced = new Dictionary<int, int>();

        public InteriorsScript()
        {
            LoadConfig();
            Tick += OnTick;
            Aborted += (s, e) => ReleaseEverything("script stopped");
            Log("INIT LivingInteriors 1.0 maxPeds=" + maxPeds + " density=" + density.ToString(Inv) + " doors=" + doorsOn + " police=" + policeInside);
        }

        // =================================================================== config
        private void LoadConfig()
        {
            try
            {
                ScriptSettings c = ScriptSettings.Load(IniPath);
                enabled = c.GetValue("General", "Enabled", true);
                notify = c.GetValue("General", "Notifications", true);
                maxPeds = Math.Max(4, Math.Min(40, c.GetValue("Life", "MaxPeds", 16)));
                density = InteriorRules.Clamp(c.GetValue<float>("Life", "Density", 1f, Inv), .2f, 2f);
                conversations = c.GetValue("Life", "Conversations", true);
                staffCalls = c.GetValue("Life", "WitnessesCall911", true);
                policeInside = c.GetValue("Police", "IndoorSearch", true);
                witnessesOn = c.GetValue("Police", "WitnessesPoint", true);
                crowdOn = c.GetValue("Police", "CrowdCover", true);
                maxOfficers = Math.Max(0, Math.Min(10, c.GetValue("Police", "MaxOfficersInside", 6)));
                doorsOn = c.GetValue("Doors", "BuildingDoors", true);
                backExits = c.GetValue("Doors", "BackExits", true);
                intrusionCalls = c.GetValue("Doors", "IntrusionCallsPolice", false);
                fadeMs = Math.Max(0, Math.Min(1000, c.GetValue("Doors", "FadeMs", 250)));
            }
            catch (Exception ex) { Log("CONFIG_ERROR " + ex.Message); }
        }

        // =================================================================== loop
        private void OnTick(object sender, EventArgs e)
        {
            if (!enabled) return;
            Ped me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            int now = Game.GameTime;
            try
            {
                if (Game.IsMissionActive || Function.Call<bool>(Hash.IS_CUTSCENE_ACTIVE) || Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS))
                {
                    // Missions script their own interiors: hand everything back.
                    if (npcs.Count > 0 || team.Count > 0 || survey != null) ReleaseEverything("mission");
                    return;
                }
                DoorFrame(me, now);
                if (now >= nextFast) { nextFast = now + 100; TrackInterior(me, now); SurveyStep(me, now); DoorScan(me, now); }
                if (now >= nextSlow)
                {
                    nextSlow = now + 500;
                    if (survey != null && survey.Ready)
                    {
                        Direct(me, now);
                        if (policeInside) Police(me, now);
                    }
                    else if (npcs.Count > 0 && interior == 0 && now - leftAt > 6000) ReleaseNpcs(me, false);
                    PoliceOutside(me, now);
                    Publish(me, now);
                }
            }
            catch (Exception ex)
            {
                Log("TICK_ERROR " + ex.GetType().Name + " " + ex.Message);
                nextSlow = now + 2000;
            }
        }

        // =================================================================== interior tracking
        private static int InteriorOf(Entity e) { return Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, e); }

        private static int InteriorAt(Vector3 p) { return Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, p.X, p.Y, p.Z); }

        private static Vector3 InteriorOrigin(int id)
        {
            OutputArgument pos = new OutputArgument(), name = new OutputArgument();
            Function.Call(Hash.GET_INTERIOR_LOCATION_AND_NAMEHASH, id, pos, name);
            return pos.GetResult<Vector3>();
        }

        private static int InteriorName(int id)
        {
            OutputArgument pos = new OutputArgument(), name = new OutputArgument();
            Function.Call(Hash.GET_INTERIOR_LOCATION_AND_NAMEHASH, id, pos, name);
            return name.GetResult<int>();
        }

        private void TrackInterior(Ped me, int now)
        {
            int id = me.IsInVehicle() ? 0 : InteriorOf(me);
            if (id == 0)
            {
                lastOutsidePos = me.Position;
                lastOutsideAt = now;
                if (interior != 0) { Log("LEAVE " + interior + " " + Stats()); interior = 0; leftAt = now; }
                // A short step out the door keeps the room as it was; a real departure empties it.
                if (survey != null && now - leftAt > 6000) EndInterior(me, "left");
                return;
            }
            if (id == interior) return;
            if (survey != null && survey.Interior == id && now - leftAt < 6000) { interior = id; return; }   // back in before the room emptied
            if (survey != null) EndInterior(me, "changed room");
            interior = id;
            interiorSince = now;
            Vector3 origin = InteriorOrigin(id);
            if (InteriorRules.NearHome(origin.X, origin.Y, origin.Z) || InteriorRules.NearHome(me.Position.X, me.Position.Y, me.Position.Z))
            {
                Log("ENTER " + id + " hero's home: left as is");
                return;
            }
            Vector3 entrance = door != null && door.TemplateId == id ? door.InPos : (now - lastOutsideAt < 4000 ? lastOutsidePos : me.Position);
            survey = new Survey(id, origin, entrance, me.Position, InteriorName(id));
            Log("ENTER " + id + " name=" + survey.NameHash + " at " + Fmt(me.Position) + " origin=" + Fmt(origin));
        }

        private void EndInterior(Ped me, string why)
        {
            if (survey != null) Log("END " + survey.Interior + " (" + why + ") " + Stats());
            ReleaseNpcs(me, false);
            ReleaseTeam(false);
            survey = null;
            incident = Threat.None;
            pendingCall = null;
        }

        private void ReleaseEverything(string why)
        {
            try
            {
                Log("RELEASE " + why);
                Ped me = Game.Player.Character;
                ReleaseNpcs(me, true);
                ReleaseTeam(true);
                ReleasePerimeter(true);
                survey = null;
                interior = 0;
                StopWarm();
                Unpin();
                door = null;
                facing = null;
                if (GTA.UI.Screen.IsFadedOut) GTA.UI.Screen.FadeIn(0);
                Publish(me, Game.GameTime);
            }
            catch (Exception ex) { Log("RELEASE_ERROR " + ex.Message); }
        }

        private string Stats()
        {
            return "npcs=" + npcs.Count + " team=" + team.Count + " spawned=" + stSpawned + " calls=" + stCalls + " tips=" + stTips + " doors=" + stDoors;
        }

        // =================================================================== sharing with other mods
        // Tactical Pursuit reads these (same AppDomain): crowd cover and witness tips.
        private void Publish(Ped me, int now)
        {
            bool inside = survey != null && survey.Ready && interior != 0;
            SetData("LivingInteriors.Inside", inside);
            float cover = 0f;
            if (inside && crowdOn && me != null && me.Exists())
            {
                int n = 0;
                foreach (Ped p in World.GetNearbyPeds(me, 4f))
                {
                    if (p == null || !p.Exists() || p.IsDead || !p.IsHuman || IsCop(p) || p.IsFleeing) continue;
                    n++;
                }
                bool armed = me.Weapons.Current != null && me.Weapons.Current.Hash != WeaponHash.Unarmed;
                cover = InteriorRules.CrowdCover(n, me.IsWalking, me.IsSprinting || me.IsRunning, armed);
            }
            lastCover = cover;
            SetData("LivingInteriors.Crowd", new double[] { cover, now });
        }

        private static void SetData(string key, object value)
        {
            try { AppDomain.CurrentDomain.SetData(key, value); } catch { }
        }

        private static object GetData(string key)
        {
            try { return AppDomain.CurrentDomain.GetData(key); } catch { return null; }
        }

        // Tactical Pursuit phase: -1 absent, 0 idle, 1 contact, 2 lost, 3 search.
        private static int PursuitPhase()
        {
            object o = GetData("TacticalPursuit.Phase");
            return o is int ? (int)o : -1;
        }

        private static bool PursuitLkp(out Vector3 lkp)
        {
            float[] f = GetData("TacticalPursuit.Lkp") as float[];
            lkp = f != null && f.Length >= 3 ? new Vector3(f[0], f[1], f[2]) : Vector3.Zero;
            return f != null && f.Length >= 3;
        }

        private void PublishTip(Vector3 p, int now)
        {
            SetData("LivingInteriors.Tip", new double[] { p.X, p.Y, p.Z, now });
            stTips++;
        }

        // =================================================================== helpers
        private static bool IsCop(Ped p)
        {
            int t = Function.Call<int>(Hash.GET_PED_TYPE, p);
            return t == 6 || t == 27;
        }

        private static int Hour() { return Function.Call<int>(Hash.GET_CLOCK_HOURS); }
        private static int Minute() { return Function.Call<int>(Hash.GET_CLOCK_MINUTES); }
        private static int Day() { return Function.Call<int>(Hash.GET_CLOCK_DAY_OF_WEEK); }

        private static float MsPerGameMinute()
        {
            int ms = Function.Call<int>(Hash.GET_MILLISECONDS_PER_GAME_MINUTE);
            return ms > 0 ? ms : 2000f;
        }

        private static readonly int FullAuto = unchecked((int)0xC6EE6B4C);   // FIRING_PATTERN_FULL_AUTO

        // Nearest point of the navigation mesh, or Vector3.Zero when there is none.
        private static Vector3 SafeCoord(Vector3 p, bool pavement, int flags)
        {
            OutputArgument o = new OutputArgument();
            if (!Function.Call<bool>(Hash.GET_SAFE_COORD_FOR_PED, p.X, p.Y, p.Z, pavement, o, flags)) return Vector3.Zero;
            return o.GetResult<Vector3>();
        }

        private static bool Visible(Vector3 p) { return Function.Call<bool>(Hash.IS_SPHERE_VISIBLE, p.X, p.Y, p.Z + 1f, .6f); }

        private static bool ClearLine(Vector3 a, Vector3 b, Entity ignore)
        {
            RaycastResult r = World.Raycast(a, b, IntersectFlags.Map, ignore);
            return !r.DidHit;
        }

        private static float Flat(Vector3 a, Vector3 b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }

        private static float HeadingTo(Vector3 from, Vector3 to)
        {
            float h = (float)(Math.Atan2(-(to.X - from.X), to.Y - from.Y) * 180.0 / Math.PI);
            return h < 0f ? h + 360f : h;
        }

        private static string Fmt(Vector3 p) { return p.X.ToString("0.0", Inv) + "," + p.Y.ToString("0.0", Inv) + "," + p.Z.ToString("0.0", Inv); }

        private static string Street(Vector3 p)
        {
            string s = World.GetStreetName(p);
            return string.IsNullOrEmpty(s) ? World.GetZoneLocalizedName(p) : s;
        }

        private void Notify(string text)
        {
            if (notify) GTA.UI.Notification.PostTicker(text, false, false);
        }

        private static void Log(string line)
        {
            try
            {
                FileInfo fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 1024 * 1024) File.Delete(LogPath);
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss", Inv) + " " + line + Environment.NewLine);
            }
            catch { }
        }
    }
}
