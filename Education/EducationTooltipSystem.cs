using System.Collections.Generic;
using Game.Buildings;
using Game.Simulation;
using Game.Tools;
using Game.UI.Localization;
using Game.UI.Tooltip;
using Unity.Entities;
using UnityEngine.Scripting;

namespace Education
{
    /// <summary>
    /// While the Education Planner view is open, hovering a home shows its kids by where they stand
    /// with elementary school, and hovering an elementary school shows its students and seats.
    /// </summary>
    public partial class EducationTooltipSystem : TooltipSystemBase
    {
        public const string kLinePath = "EducationPlannerLine";

        private ToolSystem m_ToolSystem;
        private ToolRaycastSystem m_ToolRaycastSystem;
        private SimulationSystem m_SimulationSystem;
        private EntityQuery m_TimeQuery;
        private SchoolDistanceParams m_Distance;
        private Entity m_LastBuilding;
        private float m_LastCounted = -10f;
        private readonly List<StringTooltip> m_Lines = new List<StringTooltip>();
        private int m_Used;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_ToolRaycastSystem = World.GetOrCreateSystemManaged<ToolRaycastSystem>();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_TimeQuery = KidLookups.CreateTimeQuery(this);
            m_Distance = SchoolDistanceParams.Create(this);

            // Declare up front which data this system reads, so CompleteDependency() waits for any
            // simulation jobs still writing it, from the very first frame.
            KidLookups.Create(this, 0);
            GetBufferLookup<Renter>(true);
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (EducationInfoview.Infoview == null || m_ToolSystem.activeInfoview != EducationInfoview.Infoview)
                return;
            if (Mod.Settings != null && !Mod.Settings.ShowHoverReadout)
                return;
            if (!m_ToolRaycastSystem.GetRaycastResult(out Game.Common.RaycastResult result))
                return;

            Entity building = result.m_Owner;
            if (!EntityManager.HasComponent<Building>(building))
                return;

            // Hovering an extension (a school's extra wing, say) reads its main building.
            if (EntityManager.HasComponent<Game.Common.Owner>(building))
            {
                Entity owner = EntityManager.GetComponentData<Game.Common.Owner>(building).m_Owner;
                if (EntityManager.HasComponent<Building>(owner))
                    building = owner;
            }

            // Counting means waiting for the simulation to finish writing, so it's done twice a
            // second at most; in between, the same lines are shown again.
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (building == m_LastBuilding && now - m_LastCounted < 0.5f)
            {
                for (int i = 0; i < m_Used; i++)
                    AddMouseTooltip(m_Lines[i]);
                return;
            }
            m_LastBuilding = building;
            m_LastCounted = now;
            m_Used = 0;

            KidLookups lookups = KidLookups.Create(this, KidLookups.GetToday(m_TimeQuery, m_SimulationSystem));
            CompleteDependency();

            // Why this home, school or workplace is grey although it has numbers.
            if (!lookups.InDistrict(building) && (EducationColorSystem.CurrentTab == EducationInfoview.WorkersTab
                || EntityManager.HasComponent<Game.Buildings.School>(building) || EntityManager.HasComponent<ResidentialProperty>(building)))
                AddLine("Outside the picked districts: not colored, and not in the panel's numbers", TooltipColor.Info);

            if (EducationColorSystem.CurrentTab == EducationInfoview.WorkersTab)
            {
                AddWorkerLines(building, lookups);
                AddLinesSummary(building);
                return;
            }

            if (EntityManager.HasComponent<Game.Buildings.School>(building))
            {
                SchoolSeats seats = lookups.CountSchool(building);
                if (seats.Level < 1 || seats.Level > 4)
                    return;
                string levelName = EducationInfoview.LevelNames[seats.Level];
                if (!seats.Working)
                {
                    AddLine($"{levelName}: not working right now, so no free seats ({Num(seats.Students)} students on the roll)", TooltipColor.Error);
                    return;
                }
                if (seats.Capacity < seats.FullCapacity)
                    AddLine($"Running at {Unity.Mathematics.math.round(seats.Efficiency * 100f)}%, so it offers only {Num(seats.Capacity)} of its {Num(seats.FullCapacity)} seats",
                        TooltipColor.Warning);
                if (!seats.IsElementary)
                {
                    // Higher levels: the essentials only.
                    AddSeatLines(seats, $"{levelName}: {Num(seats.Students)} of {Num(seats.Capacity)} seats taken ({Percent(seats.Students, seats.Capacity)})");
                    if (seats.Students > 0)
                        AddLine($"Dropout rate: {Unity.Mathematics.math.round(seats.DropoutRisk * 100f)}% (the game's estimate)",
                            seats.DropoutRisk >= 0.25f ? TooltipColor.Warning : TooltipColor.Info);
                    if (seats.Districts > 0)
                        AddLine(seats.Districts == 1 ? "Only takes students from 1 district" : $"Only takes students from {seats.Districts} districts", TooltipColor.Info);
                    AddTripLines(building);
                    AddLinesSummary(building);
                    return;
                }
                AddSeatLines(seats, $"Students: {Num(seats.Students)} of {Num(seats.Capacity)} seats ({Percent(seats.Students, seats.Capacity)})");
                if (seats.LeavingSoon > 0)
                    AddLine($"Seats freeing up in the next {KidLookups.kForecastDays} months (students turning teen): {Num(seats.LeavingSoon)}", TooltipColor.Info);
                if (seats.Districts > 0)
                    AddLine(seats.Districts == 1 ? "Only takes children from 1 district" : $"Only takes children from {seats.Districts} districts", TooltipColor.Info);
                AddGraduationLines(building);
                AddTripLines(building);
                AddLinesSummary(building);
                if (kDebugLog)
                    LogSchoolAges(building, lookups.Today);
                return;
            }

            if (!EntityManager.HasComponent<ResidentialProperty>(building) || !EntityManager.HasBuffer<Renter>(building))
                return;
            KidCounts kids = lookups.CountHome(EntityManager.GetBuffer<Renter>(building, true));
            int tab = EducationColorSystem.CurrentTab;
            if (tab > 0)
            {
                // Higher-level tabs: who here could study at this level, and who already does.
                int level = EducationInfoview.LevelOfTab(tab);
                string name = EducationInfoview.LevelNames[level].ToLowerInvariant();
                int candidates = kids.GetCandidates(level);
                int studying = kids.GetStudying(level);
                int outside = kids.GetOutside(level);
                AddLine(outside > 0 ? $"Studying at {name}: {Num(studying)} ({Num(outside)} outside the city)" : $"Studying at {name}: {Num(studying)}",
                    outside > 0 ? TooltipColor.Warning : TooltipColor.Info);
                AddLine($"Could go to {name} but don't: {Num(candidates)}", candidates > 0 ? TooltipColor.Warning : TooltipColor.Info);
                AddLinesSummary(building);
                return;
            }
            if (kDebugLog && kids.NotPassedSoon > 0)
                LogNotGraduated(building, lookups.Today);
            if (kids.Children == 0)
            {
                AddLine("No children live here", TooltipColor.Info);
                if (kids.MissedTeens > 0)
                    AddLine($"Teens who missed elementary school: {Num(kids.MissedTeens)}", TooltipColor.Error);
                return;
            }
            AddLine($"Children of elementary school age: {Num(kids.SchoolAge)}", TooltipColor.Info);
            if (kids.SchoolAge > 0)
            {
                AddLine(kids.LeavingSoon > 0
                        ? $"In elementary school: {Num(kids.InSchool)} ({Num(kids.LeavingSoon)} leave within {KidLookups.kForecastDays} months)"
                        : $"In elementary school: {Num(kids.InSchool)}", TooltipColor.Success);
                AddLine(kids.WithoutPlace > 0
                        ? $"Without a school place: {Num(kids.WithoutPlace)} (longest wait {Days(kids.LongestWait)})"
                        : "Without a school place: 0", kids.WithoutPlace > 0 ? TooltipColor.Warning : TooltipColor.Info);
                if (kids.NotPassedSoon > 0)
                    AddLine($"Not graduated yet, turning teen within {KidLookups.kRunningOutDays} months: {Num(kids.NotPassedSoon)}", TooltipColor.Error);
                if (kids.RunningOut > 0)
                    AddLine($"Running out of time (under {KidLookups.kRunningOutDays} months before they turn teen): {Num(kids.RunningOut)}", TooltipColor.Error);
            }
            if (kids.TooYoung > 0)
                AddLine(kids.StartingSoon > 0
                        ? $"Too young for school yet: {Num(kids.TooYoung)} ({Num(kids.StartingSoon)} start within {KidLookups.kForecastDays} months)"
                        : $"Too young for school yet: {Num(kids.TooYoung)}", TooltipColor.Info);
            if (kids.MissedTeens > 0)
                AddLine($"Teens who missed elementary school: {Num(kids.MissedTeens)}", TooltipColor.Error);
            // The same number as "Walking distance to Elementary School" in the home's happiness panel,
            // only shown when it costs the children well-being.
            m_Distance.Fill(EntityManager, ref lookups);
            int distance = lookups.SchoolDistance(building, EntityManager.GetBuffer<Renter>(building, true), out _);
            if (distance < 0)
                AddLine($"Walking distance to elementary school: {distance} (less happy children, slower to graduate)", TooltipColor.Warning);
            AddLinesSummary(building);
        }

        /// <summary>
        /// Students and free seats. After a budget cut or a staff shortage a school can have more
        /// students than the seats it now offers: they keep their places, but nobody new gets in.
        /// </summary>
        private void AddSeatLines(SchoolSeats seats, string usualLine)
        {
            if (seats.Students > seats.Capacity)
            {
                AddLine($"Students: {Num(seats.Students)}, more than the {Num(seats.Capacity)} seats it offers now", TooltipColor.Warning);
                AddLine($"They keep their places, but no new students until fewer than {Num(seats.Capacity)} are left", TooltipColor.Warning);
                return;
            }
            AddLine(usualLine, seats.Free > 0 ? TooltipColor.Info : TooltipColor.Warning);
            AddLine(seats.Free > 0 ? $"Free seats: {Num(seats.Free)}" : "Full: no free seats", seats.Free > 0 ? TooltipColor.Success : TooltipColor.Warning);
        }

        /// <summary>
        /// For the selected building: what its school trip lines show. For the building at the other
        /// end of one of its lines: that route's children and trip time.
        /// </summary>
        private void AddLinesSummary(Entity building)
        {
            if (SchoolCommuteSystem.SummaryBuilding != Entity.Null && SchoolCommuteSystem.SummaryBuilding != building
                && SchoolCommuteSystem.TryGetRoute(building, out int routeChildren, out float routeMinutes))
            {
                bool workers = EducationColorSystem.CurrentTab == EducationInfoview.WorkersTab;
                string to = SchoolCommuteSystem.SummaryIsSchool
                    ? (workers ? "Trip to the selected workplace" : "Trip to the selected school")
                    : "Trip from the selected home";
                string time = routeMinutes >= 0f ? $"about {Unity.Mathematics.math.round(routeMinutes)} min" : "trip time not known yet";
                string who = EducationColorSystem.CurrentTab == 0
                    ? (routeChildren == 1 ? "child" : "children")
                    : workers ? (routeChildren == 1 ? "overqualified worker" : "overqualified workers")
                    : (routeChildren == 1 ? "student" : "students");
                AddLine($"{to}: {Num(routeChildren)} {who}, {time}", TooltipColor.Info);
                return;
            }
            if (SchoolCommuteSystem.SummaryBuilding != building || SchoolCommuteSystem.SummaryTotalRoutes == 0)
                return;
            bool workersTab = EducationColorSystem.CurrentTab == EducationInfoview.WorkersTab;
            string what = SchoolCommuteSystem.SummaryIsSchool ? "homes" : workersTab ? "workplaces" : "schools";
            string people = EducationColorSystem.CurrentTab == 0 ? "children" : workersTab ? "overqualified workers" : "students";
            string text = SchoolCommuteSystem.SummaryShownRoutes < SchoolCommuteSystem.SummaryTotalRoutes
                ? $"Lines: the {SchoolCommuteSystem.SummaryShownRoutes} busiest of {SchoolCommuteSystem.SummaryTotalRoutes} {what} ({Num(SchoolCommuteSystem.SummaryShownChildren)} of {Num(SchoolCommuteSystem.SummaryTotalChildren)} {people})"
                : $"Lines: {SchoolCommuteSystem.SummaryTotalRoutes} {what}, {Num(SchoolCommuteSystem.SummaryTotalChildren)} {people}";
            if (SchoolCommuteSystem.SummaryLongestMinutes > 0f)
                text += $"; longest trip {Unity.Mathematics.math.round(SchoolCommuteSystem.SummaryLongestMinutes)} min";
            AddLine(text, TooltipColor.Info);
        }

        // Temporary: writes the details of children flagged "Not graduated yet" to Education.Mod.log
        // when their home is hovered, to check the game's graduation numbers. Off before release.
        private static readonly bool kDebugLog = false;
        private Entity m_LastLogged;
        private float m_LastLoggedTime;

        /// <summary>The school's efficiency and its students' daily chance to graduate.</summary>
        private bool TryGetGraduation(Entity school, out float efficiency, out float averageChance, out int notGraduated, out int students)
        {
            efficiency = 1f;
            averageChance = 0f;
            notGraduated = 0;
            students = 0;
            if (!EntityManager.HasComponent<Game.Prefabs.PrefabRef>(school))
                return false;
            Entity prefab = EntityManager.GetComponentData<Game.Prefabs.PrefabRef>(school).m_Prefab;
            if (!EntityManager.HasComponent<Game.Prefabs.SchoolData>(prefab))
                return false;
            Game.Prefabs.SchoolData data = EntityManager.GetComponentData<Game.Prefabs.SchoolData>(prefab);
            if (EntityManager.HasBuffer<InstalledUpgrade>(school))
                Game.Prefabs.UpgradeUtils.CombineStats(EntityManager, ref data, EntityManager.GetBuffer<InstalledUpgrade>(school, true));
            BufferLookup<Efficiency> efficiencies = GetBufferLookup<Efficiency>(true);
            efficiency = BuildingUtils.GetEfficiency(school, ref efficiencies);
            if (!EntityManager.HasBuffer<Game.Buildings.Student>(school))
                return true;
            DynamicBuffer<Game.Buildings.Student> buffer = EntityManager.GetBuffer<Game.Buildings.Student>(school, true);
            students = buffer.Length;
            float sum = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                Entity student = buffer[i].m_Student;
                if (!EntityManager.HasComponent<Game.Citizens.Citizen>(student))
                    continue;
                Game.Citizens.Citizen citizen = EntityManager.GetComponentData<Game.Citizens.Citizen>(student);
                if (citizen.GetEducationLevel() >= data.m_EducationLevel)
                    continue;
                notGraduated++;
                sum += DailyChance(citizen, data, efficiency);
            }
            averageChance = notGraduated > 0 ? sum / notGraduated : 0f;
            return true;
        }

        /// <summary>
        /// The game's chance for one elementary student to graduate on a given day (GraduationSystem):
        /// it skips each student half the days at random, and on the other half uses this formula.
        /// </summary>
        private static float DailyChance(Game.Citizens.Citizen citizen, Game.Prefabs.SchoolData data, float efficiency)
        {
            float willingness = citizen.GetPseudoRandom(Game.Citizens.CitizenPseudoRandom.StudyWillingness).NextFloat();
            float chance = Game.Simulation.GraduationSystem.GetGraduationProbability(
                1, citizen.m_WellBeing, data.m_GraduationModifier, default, default, willingness, efficiency);
            return 0.5f * Unity.Mathematics.math.saturate(chance);
        }

        /// <summary>Clock minutes from which a school trip counts as long on the school tooltip (yellow on the lines).</summary>
        private const float kLongTripMinutes = SchoolCommuteSystem.kMidTripMinutes;

        private void AddTripLines(Entity school)
        {
            if (!EntityManager.HasBuffer<Game.Buildings.Student>(school))
                return;
            DynamicBuffer<Game.Buildings.Student> buffer = EntityManager.GetBuffer<Game.Buildings.Student>(school, true);
            int known = 0, longTrips = 0;
            float sum = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                Entity child = buffer[i].m_Student;
                if (!EntityManager.HasComponent<Game.Citizens.Student>(child))
                    continue;
                float trip = EntityManager.GetComponentData<Game.Citizens.Student>(child).m_LastCommuteTime;
                if (trip <= 0f)
                    continue;
                float minutes = SchoolCommuteSystem.TripMinutes(trip);
                known++;
                sum += minutes;
                if (minutes > kLongTripMinutes)
                    longTrips++;
            }
            if (known == 0)
                return;
            string text = $"Average trip: about {Unity.Mathematics.math.round(sum / known)} min";
            if (longTrips > 0)
                text += $"  ·  {Num(longTrips)} {(longTrips == 1 ? "student travels" : "students travel")} over {kLongTripMinutes:0} min";
            AddLine(text, longTrips > 0 ? TooltipColor.Warning : TooltipColor.Info);
        }

        private void AddGraduationLines(Entity school)
        {
            if (!TryGetGraduation(school, out float efficiency, out float chance, out int notGraduated, out _))
                return;
            if (efficiency < 0.995f)
                AddLine("Below 100% (staff, budget, power, water...): this also lowers the chance to graduate",
                    efficiency < 0.75f ? TooltipColor.Warning : TooltipColor.Info);
            if (notGraduated > 0)
                AddLine($"Not graduated yet: {Num(notGraduated)}, each with about {Unity.Mathematics.math.round(chance * 100f)}% chance a month",
                    chance < 0.15f ? TooltipColor.Warning : TooltipColor.Info);
        }

        // Temporary: per age, how many of a school's students have graduated, and whether the game's
        // graduation system is running at all.
        private System.Collections.Generic.HashSet<Entity> m_Watch;
        private Entity m_WatchSchool;
        private int m_WatchDay;

        private void LogSchoolAges(Entity school, int today)
        {
            if (school == m_LastLogged && UnityEngine.Time.realtimeSinceStartup - m_LastLoggedTime < 5f)
                return;
            m_LastLogged = school;
            m_LastLoggedTime = UnityEngine.Time.realtimeSinceStartup;
            Game.Simulation.GraduationSystem graduation = World.GetExistingSystemManaged<Game.Simulation.GraduationSystem>();
            Mod.log.Info($"[debug] school {school.Index}: graduation system {(graduation == null ? "missing" : graduation.Enabled ? "enabled" : "DISABLED")}");
            if (!EntityManager.HasBuffer<Game.Buildings.Student>(school))
                return;
            DynamicBuffer<Game.Buildings.Student> buffer = EntityManager.GetBuffer<Game.Buildings.Student>(school, true);
            int[] total = new int[40], graduated = new int[40];
            int noFrame = 0;
            for (int i = 0; i < buffer.Length; i++)
            {
                Entity student = buffer[i].m_Student;
                if (!EntityManager.HasComponent<Game.Citizens.Citizen>(student))
                    continue;
                if (!EntityManager.HasComponent<Game.Simulation.UpdateFrame>(student))
                    noFrame++;
                Game.Citizens.Citizen citizen = EntityManager.GetComponentData<Game.Citizens.Citizen>(student);
                int age = Unity.Mathematics.math.clamp(today - citizen.m_BirthDay, 0, 39);
                total[age]++;
                if (citizen.GetEducationLevel() >= 1)
                    graduated[age]++;
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int a = 0; a < 40; a++)
            {
                if (total[a] > 0)
                    sb.Append($" {a}m: {graduated[a]}/{total[a]}");
            }
            Mod.log.Info($"[debug] school {school.Index}: graduated/students by age:{sb}; students without update frame: {noFrame}");

            // Follow the same students over time: who was not graduated at the first look, and how many
            // of them have graduated since. With the game's 50% chance a month, most should within 2-3 months.
            if (m_Watch == null || m_WatchSchool != school)
            {
                m_Watch = new System.Collections.Generic.HashSet<Entity>();
                m_WatchSchool = school;
                m_WatchDay = today;
                for (int i = 0; i < buffer.Length; i++)
                {
                    Entity student = buffer[i].m_Student;
                    if (EntityManager.HasComponent<Game.Citizens.Citizen>(student)
                        && EntityManager.GetComponentData<Game.Citizens.Citizen>(student).GetEducationLevel() == 0)
                        m_Watch.Add(student);
                }
                Mod.log.Info($"[debug] school {school.Index}: now following {m_Watch.Count} students who haven't graduated");
            }
            else
            {
                int nowGraduated = 0, stillNot = 0, gone = 0;
                foreach (Entity student in m_Watch)
                {
                    if (!EntityManager.HasComponent<Game.Citizens.Citizen>(student) || !EntityManager.HasComponent<Game.Citizens.Student>(student))
                    {
                        gone++;
                        continue;
                    }
                    if (EntityManager.GetComponentData<Game.Citizens.Citizen>(student).GetEducationLevel() >= 1)
                        nowGraduated++;
                    else
                        stillNot++;
                }
                Mod.log.Info($"[debug] school {school.Index}: {today - m_WatchDay} months after the first look: {nowGraduated} graduated, {stillNot} still not, {gone} left school or the city");
            }
        }

        private void LogNotGraduated(Entity building, int today)
        {
            if (building == m_LastLogged)
                return;
            m_LastLogged = building;
            int teen = KidLookups.TeenAgeInDays;
            DynamicBuffer<Renter> renters = EntityManager.GetBuffer<Renter>(building, true);
            for (int r = 0; r < renters.Length; r++)
            {
                Entity household = renters[r].m_Renter;
                if (!EntityManager.HasBuffer<Game.Citizens.HouseholdCitizen>(household))
                    continue;
                DynamicBuffer<Game.Citizens.HouseholdCitizen> members = EntityManager.GetBuffer<Game.Citizens.HouseholdCitizen>(household, true);
                for (int m = 0; m < members.Length; m++)
                {
                    Entity child = members[m].m_Citizen;
                    if (!EntityManager.HasComponent<Game.Citizens.Student>(child) || !EntityManager.HasComponent<Game.Citizens.Citizen>(child))
                        continue;
                    Game.Citizens.Student student = EntityManager.GetComponentData<Game.Citizens.Student>(child);
                    Game.Citizens.Citizen citizen = EntityManager.GetComponentData<Game.Citizens.Citizen>(child);
                    int days = today - citizen.m_BirthDay;
                    if (student.m_Level != 1 || citizen.GetEducationLevel() != 0 || days < teen - KidLookups.kRunningOutDays)
                        continue;
                    string school = $"school {student.m_School.Index}";
                    float efficiency = 1f, chance = -1f, modifier = 0f;
                    if (EntityManager.HasComponent<Game.Prefabs.PrefabRef>(student.m_School))
                    {
                        Entity prefab = EntityManager.GetComponentData<Game.Prefabs.PrefabRef>(student.m_School).m_Prefab;
                        if (EntityManager.HasComponent<Game.Prefabs.SchoolData>(prefab))
                        {
                            Game.Prefabs.SchoolData data = EntityManager.GetComponentData<Game.Prefabs.SchoolData>(prefab);
                            if (EntityManager.HasBuffer<InstalledUpgrade>(student.m_School))
                                Game.Prefabs.UpgradeUtils.CombineStats(EntityManager, ref data, EntityManager.GetBuffer<InstalledUpgrade>(student.m_School, true));
                            BufferLookup<Efficiency> efficiencies = GetBufferLookup<Efficiency>(true);
                            efficiency = BuildingUtils.GetEfficiency(student.m_School, ref efficiencies);
                            modifier = data.m_GraduationModifier;
                            chance = DailyChance(citizen, data, efficiency);
                        }
                    }
                    Mod.log.Info($"[debug] child {child.Index}: {days} months old, well-being {citizen.m_WellBeing}, health {citizen.m_Health}, education {citizen.GetEducationLevel()}, " +
                        $"{school} (efficiency {efficiency:0.00}, graduation modifier {modifier:0.00}), daily chance {chance:0.000}");
                }
            }
        }

        // Shown as months: each game "day" (a day-night cycle) moves the calendar on one month.
        private static readonly string[] kEducationNames = { "Uneducated", "Poorly educated", "Educated", "Well educated", "Highly educated" };

        /// <summary>Workers tab: residents working below their education, and a workplace's overqualified staff.</summary>
        private void AddWorkerLines(Entity building, KidLookups lookups)
        {
            if (EntityManager.HasComponent<ResidentialProperty>(building) && EntityManager.HasBuffer<Renter>(building))
            {
                KidCounts home = lookups.CountHome(EntityManager.GetBuffer<Renter>(building, true));
                if (home.Workers > 0)
                {
                    string gap = home.Overqualified > 0
                        ? $" (on average {((float)home.GapSum / home.Overqualified).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} levels below)"
                        : "";
                    AddLine($"Residents working below their education: {Num(home.Overqualified)} of {Num(home.Workers)}{gap}",
                        home.Overqualified > 0 ? TooltipColor.Warning : TooltipColor.Info);
                }
                else
                {
                    AddLine("No working residents", TooltipColor.Info);
                }
            }

            bool hasRenters = EntityManager.HasBuffer<Renter>(building);
            KidCounts staff = lookups.CountWorkplace(building, hasRenters ? EntityManager.GetBuffer<Renter>(building, true) : default, hasRenters);
            if (staff.Workers == 0)
                return;
            AddLine($"Employees working below their education: {Num(staff.Overqualified)} of {Num(staff.Workers)} ({Percent(staff.Overqualified, staff.Workers)})",
                staff.Overqualified * 2 > staff.Workers ? TooltipColor.Warning : TooltipColor.Info);
            for (int education = 4; education >= 1; education--)
            {
                int over = staff.GetOverqualified(education);
                if (over > 0)
                    AddLine($"{kEducationNames[education]}: {Num(over)} of {Num(staff.GetWorkers(education))} in lower jobs", TooltipColor.Info);
            }
        }

        private static string Days(int n) => n == 1 ? "1 month" : $"{n} months";

        private static string Num(int n) => n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Share as "81%", the same in every language setting.</summary>
        private static string Percent(int part, int whole)
        {
            float value = whole > 0 ? 100f * part / whole : 0f;
            return value.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
        }

        private void AddLine(string text, TooltipColor color)
        {
            // Reuse tooltip widgets between frames; each needs its own path.
            if (m_Used == m_Lines.Count)
                m_Lines.Add(new StringTooltip { path = $"{kLinePath}{m_Lines.Count}" });

            StringTooltip line = m_Lines[m_Used++];
            line.value = LocalizedString.Value(text);
            line.color = color;
            AddMouseTooltip(line);
        }
    }
}
