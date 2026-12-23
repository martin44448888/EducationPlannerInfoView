using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Buildings;
using Game.Citizens;
using Game.Net;
using Game.Rendering;
using Game.Tools;
using Game.UI.InGame;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;

namespace Education
{
    /// <summary>
    /// While the Education Planner view is open and a building is selected (clicked), draws lines
    /// between it and the other ends of its children's school trips:
    ///   an elementary school -> lines to the homes its students live in;
    ///   a home               -> lines to the elementary schools its children go to.
    /// Line color is the average trip time on that route (short to long), line width the number of
    /// children. Uses the game's overlay renderer, the same one tools use for guide lines. The same
    /// look as Unemployment Info View's commute lines.
    /// </summary>
    public partial class SchoolCommuteSystem : GameSystemBase
    {
        private struct Route
        {
            public Entity Target;
            public float3 Position;
            public int Children;
            public float TripSum;
            public int TripCount;
        }

        private ToolSystem m_ToolSystem;
        private SelectedInfoUISystem m_SelectedInfoUISystem;
        private OverlayRenderSystem m_OverlayRenderSystem;

        // Rebuilt when the selection changes, and once a second after that.
        private readonly Dictionary<Entity, Route> m_Routes = new Dictionary<Entity, Route>();
        private readonly List<Route> m_Shown = new List<Route>();
        private Entity m_RoutesFor;
        private float m_RoutesTime;
        private int m_RoutesTab;
        private bool m_FromSchool; // the selected building is the school: trips run from the other end to it

        // What the lines currently show, for the hover readout ("showing the 50 busiest of 180 homes").
        public static Entity SummaryBuilding { get; private set; }
        public static bool SummaryIsSchool { get; private set; }
        public static int SummaryShownRoutes { get; private set; }
        public static int SummaryTotalRoutes { get; private set; }
        public static int SummaryShownChildren { get; private set; }
        public static int SummaryTotalChildren { get; private set; }
        public static float SummaryLongestMinutes { get; private set; }

        private const float kLineScale = 0.4f;

        /// <summary>Trip lengths in clock minutes where the line color is fully green, yellow and red.</summary>
        public const float kShortTripMinutes = 60f, kMidTripMinutes = 120f, kLongTripMinutes = 240f;

        // Every route of the current selection (drawn or not), for the hover readout of the other end.
        private static readonly Dictionary<Entity, Route> s_AllRoutes = new Dictionary<Entity, Route>();

        /// <summary>The route between the selected building and this one: children and average trip in clock minutes (-1 = not known).</summary>
        public static bool TryGetRoute(Entity other, out int children, out float minutes)
        {
            children = 0;
            minutes = -1f;
            if (SummaryBuilding == Entity.Null || !s_AllRoutes.TryGetValue(other, out Route route))
                return false;
            children = route.Children;
            minutes = route.TripCount > 0 ? TripMinutes(route.TripSum / route.TripCount) : -1f;
            return true;
        }

        // Temporary: logs the raw trip values once per selected building, to check the minutes conversion.
        private static readonly bool kLogTrips = false;
        private Entity m_LoggedFor;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_SelectedInfoUISystem = World.GetOrCreateSystemManaged<SelectedInfoUISystem>();
            m_OverlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
        }

        [Preserve]
        protected override void OnUpdate()
        {
            SummaryBuilding = Entity.Null;
            if (EducationInfoview.Infoview == null || m_ToolSystem.activeInfoview != EducationInfoview.Infoview)
                return;
            EducationSettings settings = Mod.Settings;
            if (settings != null && !settings.ShowCommuteLines)
                return;

            Entity selected = m_SelectedInfoUISystem.selectedEntity;
            if (selected == Entity.Null || !EntityManager.Exists(selected))
                return;
            // An outside connection (highway, rail, harbour, airport) can take high school, college and
            // university students when the city has no seat for them: it shows where they come from.
            bool connection = EntityManager.HasComponent<Game.Objects.OutsideConnection>(selected);
            if (!connection && !EntityManager.HasComponent<Building>(selected))
                return;
            // A selected extension (a school's extra wing) stands for its main building.
            if (EntityManager.HasComponent<Game.Common.Owner>(selected))
            {
                Entity owner = EntityManager.GetComponentData<Game.Common.Owner>(selected).m_Owner;
                if (EntityManager.HasComponent<Building>(owner))
                    selected = owner;
            }
            if (!TryGetPosition(selected, out float3 from))
                return;

            float now = UnityEngine.Time.realtimeSinceStartup;
            if (selected != m_RoutesFor || EducationColorSystem.CurrentTab != m_RoutesTab || now - m_RoutesTime > 1f)
            {
                m_RoutesFor = selected;
                m_RoutesTab = EducationColorSystem.CurrentTab;
                m_RoutesTime = now;
                m_Routes.Clear();
                m_Shown.Clear();
                bool residential = EntityManager.HasComponent<ResidentialProperty>(selected) && EntityManager.HasBuffer<Renter>(selected);
                if (EducationColorSystem.CurrentTab == EducationInfoview.WorkersTab)
                {
                    // Workers tab: a home -> where its overqualified residents work; a workplace -> where
                    // its overqualified employees live.
                    m_FromSchool = !residential;
                    if (residential)
                        AddOverqualifiedJobRoutes(selected);
                    else
                        AddOverqualifiedHomeRoutes(selected);
                }
                else
                {
                    m_FromSchool = connection || EntityManager.HasComponent<Game.Buildings.School>(selected);
                    if (m_FromSchool)
                        AddSchoolRoutes(selected, connection);
                    else if (residential)
                        AddHomeRoutes(selected);
                }
                s_AllRoutes.Clear();
                foreach (KeyValuePair<Entity, Route> pair in m_Routes)
                    s_AllRoutes[pair.Key] = pair.Value;
                KeepBusiest(settings != null ? settings.MaxCommuteLines : 50);
                if (kLogTrips && selected != m_LoggedFor && m_Routes.Count > 0)
                {
                    m_LoggedFor = selected;
                    LogTrips(selected);
                }
            }
            if (m_Shown.Count == 0)
                return;

            SummaryBuilding = selected;
            SummaryIsSchool = m_FromSchool;

            // Drawing happens in a Burst job on a worker thread, so even hundreds of lines with their
            // moving chevrons don't hold up the main thread.
            NativeArray<DrawLine> lines = new NativeArray<DrawLine>(m_Shown.Count, Allocator.TempJob);
            for (int r = 0; r < lines.Length; r++)
            {
                Route route = m_Shown[r];
                float minutes = route.TripCount > 0 ? TripMinutes(route.TripSum / route.TripCount) : -1f;
                lines[r] = new DrawLine
                {
                    Target = route.Position,
                    Color = TripColor(minutes, EducationColorSystem.CurrentTab == EducationInfoview.WorkersTab),
                    Width = LineWidth(route.Children),
                };
            }

            OverlayRenderSystem.Buffer buffer = m_OverlayRenderSystem.GetBuffer(out JobHandle dependencies);
            DrawJob job = new DrawJob
            {
                m_Buffer = buffer,
                m_Lines = lines,
                m_From = from,
                m_TowardsSelected = m_FromSchool,
                m_Outline = new UnityEngine.Color(0f, 0f, 0f, 0.55f),
                m_Animate = settings == null || settings.AnimateCommuteLines,
                m_Time = UnityEngine.Time.realtimeSinceStartup, // keeps moving while the game is paused
            };
            JobHandle handle = job.Schedule(JobHandle.CombineDependencies(Dependency, dependencies));
            m_OverlayRenderSystem.AddBufferWriter(handle);
            Dependency = lines.Dispose(handle);
        }

        /// <summary>The homes of the school's students.</summary>
        private void AddSchoolRoutes(Entity school, bool connection)
        {
            // An outside connection takes students of every higher level: show the current tab's.
            int level = EducationInfoview.LevelOfTab(EducationColorSystem.CurrentTab);
            if (!EntityManager.HasBuffer<Game.Buildings.Student>(school))
                return;
            DynamicBuffer<Game.Buildings.Student> students = EntityManager.GetBuffer<Game.Buildings.Student>(school, true);
            for (int i = 0; i < students.Length; i++)
            {
                Entity child = students[i].m_Student;
                if (!EntityManager.HasComponent<HouseholdMember>(child))
                    continue;
                if (connection && (!EntityManager.HasComponent<Game.Citizens.Student>(child)
                    || EntityManager.GetComponentData<Game.Citizens.Student>(child).m_Level != level))
                    continue;
                Entity household = EntityManager.GetComponentData<HouseholdMember>(child).m_Household;
                if (!EntityManager.HasComponent<PropertyRenter>(household))
                    continue;
                Entity home = EntityManager.GetComponentData<PropertyRenter>(household).m_Property;
                float trip = EntityManager.HasComponent<Game.Citizens.Student>(child)
                    ? EntityManager.GetComponentData<Game.Citizens.Student>(child).m_LastCommuteTime
                    : 0f;
                AddRoute(school, home, trip);
            }
        }

        /// <summary>The elementary schools the home's children go to.</summary>
        private void AddHomeRoutes(Entity home)
        {
            DynamicBuffer<Renter> renters = EntityManager.GetBuffer<Renter>(home, true);
            for (int r = 0; r < renters.Length; r++)
            {
                Entity household = renters[r].m_Renter;
                if (!EntityManager.HasBuffer<HouseholdCitizen>(household))
                    continue;
                DynamicBuffer<HouseholdCitizen> members = EntityManager.GetBuffer<HouseholdCitizen>(household, true);
                for (int m = 0; m < members.Length; m++)
                {
                    Entity child = members[m].m_Citizen;
                    if (!EntityManager.HasComponent<Game.Citizens.Student>(child))
                        continue;
                    Game.Citizens.Student student = EntityManager.GetComponentData<Game.Citizens.Student>(child);
                    // The level of the current tab: elementary, high school, college or university.
                    if (student.m_Level != EducationInfoview.LevelOfTab(EducationColorSystem.CurrentTab))
                        continue;
                    AddRoute(home, student.m_School, student.m_LastCommuteTime);
                }
            }
        }

        /// <summary>Workers tab, selected home: the workplaces of residents working below their education.</summary>
        private void AddOverqualifiedJobRoutes(Entity home)
        {
            DynamicBuffer<Renter> renters = EntityManager.GetBuffer<Renter>(home, true);
            for (int r = 0; r < renters.Length; r++)
            {
                Entity household = renters[r].m_Renter;
                if (!EntityManager.HasBuffer<HouseholdCitizen>(household))
                    continue;
                DynamicBuffer<HouseholdCitizen> members = EntityManager.GetBuffer<HouseholdCitizen>(household, true);
                for (int m = 0; m < members.Length; m++)
                {
                    Entity citizen = members[m].m_Citizen;
                    if (!EntityManager.HasComponent<Worker>(citizen) || !EntityManager.HasComponent<Citizen>(citizen))
                        continue;
                    Worker worker = EntityManager.GetComponentData<Worker>(citizen);
                    if (EntityManager.GetComponentData<Citizen>(citizen).GetEducationLevel() <= worker.m_Level)
                        continue;
                    AddRoute(home, WorkplaceBuilding(worker.m_Workplace), worker.m_LastCommuteTime);
                }
            }
        }

        /// <summary>Workers tab, selected workplace: the homes of its employees working below their education.</summary>
        private void AddOverqualifiedHomeRoutes(Entity building)
        {
            AddOverqualifiedEmployees(building, building);
            if (!EntityManager.HasBuffer<Renter>(building))
                return;
            DynamicBuffer<Renter> renters = EntityManager.GetBuffer<Renter>(building, true);
            for (int r = 0; r < renters.Length; r++)
                AddOverqualifiedEmployees(building, renters[r].m_Renter);
        }

        private void AddOverqualifiedEmployees(Entity building, Entity provider)
        {
            if (!EntityManager.HasBuffer<Game.Companies.Employee>(provider))
                return;
            DynamicBuffer<Game.Companies.Employee> employees = EntityManager.GetBuffer<Game.Companies.Employee>(provider, true);
            for (int e = 0; e < employees.Length; e++)
            {
                Entity citizen = employees[e].m_Worker;
                if (!EntityManager.HasComponent<Citizen>(citizen) || !EntityManager.HasComponent<HouseholdMember>(citizen))
                    continue;
                if (EntityManager.GetComponentData<Citizen>(citizen).GetEducationLevel() <= employees[e].m_Level)
                    continue;
                Entity household = EntityManager.GetComponentData<HouseholdMember>(citizen).m_Household;
                if (!EntityManager.HasComponent<PropertyRenter>(household))
                    continue;
                float trip = EntityManager.HasComponent<Worker>(citizen) ? EntityManager.GetComponentData<Worker>(citizen).m_LastCommuteTime : 0f;
                AddRoute(building, EntityManager.GetComponentData<PropertyRenter>(household).m_Property, trip);
            }
        }

        /// <summary>The building of a workplace: companies rent one; city services and outside connections are their own.</summary>
        private Entity WorkplaceBuilding(Entity workplace)
        {
            if (workplace != Entity.Null && EntityManager.HasComponent<PropertyRenter>(workplace))
                return EntityManager.GetComponentData<PropertyRenter>(workplace).m_Property;
            return workplace;
        }

        private void AddRoute(Entity selected, Entity target, float trip)
        {
            if (target == Entity.Null || target == selected || !TryGetPosition(target, out float3 position))
                return;
            m_Routes.TryGetValue(target, out Route route);
            route.Target = target;
            route.Position = position;
            route.Children++;
            if (trip > 0f)
            {
                route.TripSum += trip;
                route.TripCount++;
            }
            m_Routes[target] = route;
        }

        private void LogTrips(Entity selected)
        {
            List<float> raw = new List<float>();
            foreach (Route route in m_Routes.Values)
            {
                if (route.TripCount > 0)
                    raw.Add(route.TripSum / route.TripCount);
            }
            if (raw.Count == 0)
            {
                Mod.log.Info($"[debug] trips for building {selected.Index}: {m_Routes.Count} routes, no trip times known yet");
                return;
            }
            raw.Sort();
            float min = raw[0], median = raw[raw.Count / 2], max = raw[raw.Count - 1];
            Mod.log.Info($"[debug] trips for building {selected.Index} ({(m_FromSchool ? "school" : "home")}): {raw.Count} routes with a time; " +
                $"raw min {min:0.0} / median {median:0.0} / max {max:0.0} = {TripMinutes(min):0} / {TripMinutes(median):0} / {TripMinutes(max):0} clock minutes");
        }

        private void KeepBusiest(int maxLines)
        {
            m_Shown.AddRange(m_Routes.Values);
            m_Shown.Sort((a, b) => b.Children.CompareTo(a.Children));
            int total = 0;
            float longest = 0f;
            foreach (Route route in m_Shown)
            {
                total += route.Children;
                if (route.TripCount > 0)
                    longest = math.max(longest, TripMinutes(route.TripSum / route.TripCount));
            }
            SummaryTotalRoutes = m_Shown.Count;
            SummaryTotalChildren = total;
            SummaryLongestMinutes = longest;
            if (m_Shown.Count > maxLines)
                m_Shown.RemoveRange(maxLines, m_Shown.Count - maxLines);
            int shown = 0;
            foreach (Route route in m_Shown)
                shown += route.Children;
            SummaryShownRoutes = m_Shown.Count;
            SummaryShownChildren = shown;
        }

        private bool TryGetPosition(Entity building, out float3 position)
        {
            position = default;
            if (!EntityManager.Exists(building) || !EntityManager.HasComponent<Game.Objects.Transform>(building))
                return false;
            position = EntityManager.GetComponentData<Game.Objects.Transform>(building).m_Position;
            return true;
        }

        /// <summary>
        /// The trip's path duration, as minutes on the in-game clock: the game turns it into a share of
        /// a day as value * 60 / 262144, and a day is the clock's 24 hours.
        /// </summary>
        public static float TripMinutes(float trip) => trip * 60f / 262144f * 1440f;

        /// <summary>Line width in metres: grows with the number of children, slower than linearly.</summary>
        public static float LineWidth(int children) => (5f + 4f * math.sqrt(children)) * kLineScale;

        /// <summary>
        /// Short trips to long ones: green up to 1 hour on the clock, yellow at 2 hours, red from 4 hours.
        /// Children walk (no bicycles until they're teens) or take transit, and the game's clock runs
        /// fast, so even a few blocks' walk shows 30-60 minutes; measured in a big city, local routes
        /// were about 30-100 minutes, cross-town ones up to several hours.
        /// </summary>
        public static UnityEngine.Color TripColor(float minutes, bool commute = false)
        {
            // Commutes to work (Workers tab): adults bike, drive and take transit, so the same scale as
            // Unemployment Info View's commute lines: green to 20 min, yellow at 45, red from 90.
            float shortMin = commute ? 20f : kShortTripMinutes;
            float midMin = commute ? 45f : kMidTripMinutes;
            float longMin = commute ? 90f : kLongTripMinutes;
            UnityEngine.Color shortTrip = new UnityEngine.Color(0.25f, 0.85f, 0.35f);
            UnityEngine.Color midTrip = new UnityEngine.Color(1.00f, 0.85f, 0.15f);
            UnityEngine.Color longTrip = new UnityEngine.Color(0.95f, 0.20f, 0.15f);
            if (minutes < 0f)
                return new UnityEngine.Color(0.85f, 0.85f, 0.85f, 0.9f); // trip time not known yet
            UnityEngine.Color color = minutes <= midMin
                ? UnityEngine.Color.Lerp(shortTrip, midTrip, math.saturate((minutes - shortMin) / (midMin - shortMin)))
                : UnityEngine.Color.Lerp(midTrip, longTrip, math.saturate((minutes - midMin) / (longMin - midMin)));
            color.a = 0.9f;
            return color;
        }

        private struct DrawLine
        {
            public float3 Target;
            public UnityEngine.Color Color;
            public float Width;
        }

        [Unity.Burst.BurstCompile]
        private struct DrawJob : IJob
        {
            public OverlayRenderSystem.Buffer m_Buffer;
            [ReadOnly] public NativeArray<DrawLine> m_Lines;
            public float3 m_From;
            public bool m_TowardsSelected; // children travel from the other end to the selected building
            public UnityEngine.Color m_Outline;
            public bool m_Animate;
            public float m_Time;

            public void Execute()
            {
                for (int r = 0; r < m_Lines.Length; r++)
                {
                    DrawLine line = m_Lines[r];
                    Bezier4x3 curve = NetUtils.StraightCurve(m_From, line.Target);
                    m_Buffer.DrawCurve(m_Outline, line.Color, line.Width * 0.15f, OverlayRenderSystem.StyleFlags.Projected, curve, line.Width);
                    m_Buffer.DrawCircle(m_Outline, line.Color, line.Width * 0.15f, OverlayRenderSystem.StyleFlags.Projected,
                        new float2(0f, 1f), line.Target, line.Width * 2.5f);
                    if (m_Animate)
                    {
                        // The chevrons follow the children, from home to school.
                        float3 start = m_TowardsSelected ? line.Target : m_From;
                        float3 end = m_TowardsSelected ? m_From : line.Target;
                        DrawFlowChevrons(m_Buffer, start, end, line.Color, line.Width, m_Time);
                    }
                }
            }
        }

        /// <summary>
        /// Small chevrons spaced evenly along a line, drifting slowly from start to end like the game's
        /// flow arrows on pipes: a quiet hint of direction.
        /// </summary>
        private static void DrawFlowChevrons(OverlayRenderSystem.Buffer buffer, float3 start, float3 end,
            UnityEngine.Color lineColor, float width, float time)
        {
            float length = math.distance(start.xz, end.xz);
            float spacing = math.max(width * 10f, 15f);
            if (length < spacing)
                return;
            UnityEngine.Color color = new UnityEngine.Color(
                lineColor.r + (1f - lineColor.r) * 0.45f,
                lineColor.g + (1f - lineColor.g) * 0.45f,
                lineColor.b + (1f - lineColor.b) * 0.45f,
                0.85f);
            UnityEngine.Color clear = new UnityEngine.Color(color.r, color.g, color.b, 0f);
            float speed = spacing * 0.15f;
            float offset = (time * speed) % spacing;
            float3 forward = new float3(end.x - start.x, 0f, end.z - start.z) / length;
            float3 side = new float3(-forward.z, 0f, forward.x);
            float arm = width * 0.7f;
            float stroke = width * 0.22f;
            float3 back = forward * (arm * 0.7f);
            float3 out_ = side * (arm * 0.7f);
            float last = length - width * 2f;
            for (float d = offset + arm; d < last; d += spacing)
            {
                float3 tip = math.lerp(start, end, d / length);
                buffer.DrawLine(clear, color, 0f, OverlayRenderSystem.StyleFlags.Projected,
                    new Line3.Segment(tip - back + out_, tip), stroke, new float2(1f, 1f));
                buffer.DrawLine(clear, color, 0f, OverlayRenderSystem.StyleFlags.Projected,
                    new Line3.Segment(tip - back - out_, tip), stroke, new float2(1f, 1f));
            }
        }
    }
}
