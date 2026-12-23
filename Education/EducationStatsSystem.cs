using System.Collections.Generic;
using Colossal.UI.Binding;
using Game;
using Game.Buildings;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;

namespace Education
{
    /// <summary>
    /// Numbers for the whole city, or for the districts picked in the panel, for the summary at the top of the Education Planner panel (drawn by
    /// UI/Education.mjs). Counted on a worker thread about once a second while the view is open; the
    /// results are picked up on a later frame, so the simulation never waits for them.
    /// Counted home by home and school by school with the same code as the map colors and the
    /// tooltip, so the three always agree.
    /// </summary>
    public partial class EducationStatsSystem : UISystemBase
    {
        public const string kGroup = "EducationPlanner";

        // Counter slots.
        private const int kInSchool = 0, kWithoutPlace = 1, kTooYoung = 2, kHomesWithout = 3, kMostInOneHome = 4;
        private const int kSchools = 5, kStudents = 6, kSeats = 7, kFullSchools = 8, kClosedSchools = 9;
        private const int kRunningOut = 10, kMissedTeens = 11;
        private const int kStartingSoon = 12, kLeavingSoon = 13, kNotPassedSoon = 14, kHomeless = 15;

        // Higher levels (high school, college, university): a block of slots per level, from kLevel0.
        private const int kLevel0 = 16, kPerLevel = 9;
        private const int lSchools = 0, lStudents = 1, lSeats = 2, lFull = 3, lClosed = 4, lCandidates = 5, lResidents = 6, lRisk = 7, lOutside = 8;
        private static int Slot(int level, int what) => kLevel0 + (level - 2) * kPerLevel + what;
        // Workers tab: residents with a job by education (5), of them below their education (5), then
        // 2+ levels below, workplaces with staff, and workplaces where most staff are overqualified.
        private const int kWork0 = kLevel0 + 3 * kPerLevel, kOver0 = kWork0 + 5, kFarBelow = kOver0 + 5;
        private const int kStaffed = kFarBelow + 1, kMostlyOver = kFarBelow + 2;
        // Homes whose happiness panel shows a negative "Walking distance to Elementary School", and their children.
        private const int kFarHomes = kFarBelow + 3, kFarChildren = kFarBelow + 4;
        // Homeless teens who finished elementary school but aren't in high school (the game only looks for a school for a family with a home).
        private const int kHomelessTeens = kFarBelow + 5;
        private const int kCounters = kFarBelow + 6;

        private static readonly string[] kBaseNames =
        {
            "inSchool", "withoutPlace", "tooYoung", "homesWithout", "mostInOneHome",
            "schools", "students", "seats", "fullSchools", "closedSchools",
            "runningOut", "missedTeens", "startingSoon", "leavingSoon", "notPassedSoon", "homelessChildren",
        };
        private static readonly string[] kLevelNames = { "schools", "students", "seats", "fullSchools", "closedSchools", "candidates", "residentsStudying", "dropoutRisk", "studyingOutside" };

        // Binding names: the elementary ones as before; higher levels as "l2students", "l3candidates", ...
        private static string CounterName(int slot)
        {
            if (slot < kLevel0)
                return kBaseNames[slot];
            if (slot >= kWork0)
            {
                if (slot < kOver0) return "workers" + (slot - kWork0);
                if (slot < kFarBelow) return "over" + (slot - kOver0);
                if (slot == kFarBelow) return "farBelow";
                if (slot == kFarHomes) return "farHomes";
                if (slot == kFarChildren) return "farChildren";
                if (slot == kHomelessTeens) return "homelessTeens";
                return slot == kStaffed ? "workplacesStaffed" : "workplacesMostlyOver";
            }
            int level = 2 + (slot - kLevel0) / kPerLevel;
            return "l" + level + kLevelNames[(slot - kLevel0) % kPerLevel];
        }

        private ToolSystem m_ToolSystem;
        private SimulationSystem m_SimulationSystem;
        private EntityQuery m_HomeQuery;
        private EntityQuery m_SchoolQuery;
        private EntityQuery m_TimeQuery;
        private SchoolDistanceParams m_Distance;
        private EntityQuery m_HomelessQuery;
        private EntityQuery m_WorkplaceQuery;

        private ValueBinding<bool> m_ViewOpen;
        private readonly ValueBinding<int>[] m_Values = new ValueBinding<int>[kCounters];
        private ValueBinding<bool> m_HasData;

        private bool m_Pending;
        private JobHandle m_PendingHandle;
        // Background counts get at most this many frames before they're finished on the spot. Unity
        // warns ("JobTempAlloc ... more than the maximum lifespan of 4 frames") when a job's temporary
        // memory lives longer than 4 frames, and a big city can take that long to count.
        private const int kMaxPendingFrames = 3;
        private int m_PendingFrames;
        private NativeArray<int> m_Counters;
        private float m_LastCount = -10f;

        // The panel's district list: people at, or able to go to, each school level, district by district.
        // Always counted for the whole city, whatever is picked.
        private NameSystem m_NameSystem;
        private EntityQuery m_DistrictQuery;
        private NativeParallelHashMap<Entity, int4> m_ByDistrict;
        private readonly List<DistrictRow> m_Rows = new List<DistrictRow>();
        private int4 m_NoDistrict;
        private RawValueBinding m_Districts;
        private int m_FilterVersion;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_HomeQuery = GetEntityQuery(EducationColorCacheSystem.HomeQueryDesc);
            m_SchoolQuery = GetEntityQuery(EducationColorCacheSystem.SchoolQueryDesc);
            m_TimeQuery = KidLookups.CreateTimeQuery(this);
            m_Distance = SchoolDistanceParams.Create(this);
            m_WorkplaceQuery = GetEntityQuery(EducationColorCacheSystem.WorkplaceQueryDesc);
            m_HomelessQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Citizens.Household>(),
                ComponentType.ReadOnly<Game.Citizens.HomelessHousehold>(),
                ComponentType.ReadOnly<Game.Citizens.HouseholdCitizen>(),
                ComponentType.Exclude<Game.Citizens.TouristHousehold>(),
                ComponentType.Exclude<Game.Citizens.CommuterHousehold>(),
                ComponentType.Exclude<Game.Common.Deleted>(),
                ComponentType.Exclude<Temp>());

            AddBinding(m_ViewOpen = new ValueBinding<bool>(kGroup, "viewOpen", false));
            AddBinding(m_HasData = new ValueBinding<bool>(kGroup, "hasData", false));
            for (int i = 0; i < kCounters; i++)
                AddBinding(m_Values[i] = new ValueBinding<int>(kGroup, CounterName(i), 0));

            m_NameSystem = World.GetOrCreateSystemManaged<NameSystem>();
            m_DistrictQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Areas.District>(),
                ComponentType.Exclude<Game.Common.Deleted>(),
                ComponentType.Exclude<Temp>());
            AddBinding(m_Districts = new RawValueBinding(kGroup, "districts", WriteDistricts));
            // District ids are entity indexes from the list, or -1 for outside any district.
            AddBinding(new TriggerBinding<int>(kGroup, "toggleDistrict", id => Pick(id, false)));
            AddBinding(new TriggerBinding<int>(kGroup, "onlyDistrict", id => Pick(id, true)));
            AddBinding(new TriggerBinding(kGroup, "wholeCity", DistrictFilter.Clear));

            KidLookups.Create(this, 0); // declare reads up front
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_PendingHandle.Complete();
            m_Pending = false;
            if (m_Counters.IsCreated)
                m_Counters.Dispose();
            if (m_ByDistrict.IsCreated)
                m_ByDistrict.Dispose();
            DistrictFilter.Clear();
            m_Rows.Clear();
            m_NoDistrict = default;
            m_Districts.Update();
            m_HasData.Update(false);
            m_LastCount = -10f;
        }

        protected override void OnDestroy()
        {
            m_PendingHandle.Complete();
            if (m_Counters.IsCreated)
                m_Counters.Dispose();
            if (m_ByDistrict.IsCreated)
                m_ByDistrict.Dispose();
            base.OnDestroy();
        }

        private void Pick(int id, bool only)
        {
            Entity district = Entity.Null;
            if (id != DistrictFilter.kNoDistrictId)
            {
                for (int i = 0; i < m_Rows.Count; i++)
                {
                    if (m_Rows[i].District.Index == id)
                        district = m_Rows[i].District;
                }
                if (district == Entity.Null)
                    return; // deleted since the list was sent
            }
            if (only)
                DistrictFilter.PickOnly(district);
            else
                DistrictFilter.Toggle(district);
        }

        /// <summary>Rebuilds the district list from a finished count, by name.</summary>
        private void UpdateDistrictRows()
        {
            m_Rows.Clear();
            NativeArray<Entity> districts = m_DistrictQuery.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < districts.Length; i++)
            {
                m_ByDistrict.TryGetValue(districts[i], out int4 eligible);
                m_Rows.Add(new DistrictRow
                {
                    District = districts[i],
                    Name = m_NameSystem.GetRenderedLabelName(districts[i]) ?? string.Empty,
                    Eligible = eligible,
                });
            }
            districts.Dispose();
            m_Rows.Sort((a, b) =>
            {
                int byName = string.Compare(a.Name, b.Name, System.StringComparison.CurrentCultureIgnoreCase);
                return byName != 0 ? byName : a.District.Index.CompareTo(b.District.Index);
            });
            m_ByDistrict.TryGetValue(Entity.Null, out m_NoDistrict);
            DistrictFilter.KeepExisting(m_Rows);
        }

        private void WriteDistricts(IJsonWriter writer)
        {
            writer.ArrayBegin(m_Rows.Count > 0 ? m_Rows.Count + 1 : 0);
            for (int i = 0; i < m_Rows.Count; i++)
                WriteDistrict(writer, m_Rows[i].District.Index, m_Rows[i].Name, m_Rows[i].Eligible, DistrictFilter.IsPicked(m_Rows[i].District));
            if (m_Rows.Count > 0)
                WriteDistrict(writer, DistrictFilter.kNoDistrictId, "Outside any district", m_NoDistrict, DistrictFilter.NoDistrict);
            writer.ArrayEnd();
        }

        private static void WriteDistrict(IJsonWriter writer, int id, string name, int4 eligible, bool picked)
        {
            writer.TypeBegin("Education.District");
            writer.PropertyName("id");
            writer.Write(id);
            writer.PropertyName("name");
            writer.Write(name);
            writer.PropertyName("l1");
            writer.Write(eligible.x);
            writer.PropertyName("l2");
            writer.Write(eligible.y);
            writer.PropertyName("l3");
            writer.Write(eligible.z);
            writer.PropertyName("l4");
            writer.Write(eligible.w);
            writer.PropertyName("on");
            writer.Write(picked);
            writer.TypeEnd();
        }

        [Preserve]
        protected override void OnUpdate()
        {
            base.OnUpdate();
            bool open = EducationInfoview.Infoview != null && m_ToolSystem.activeInfoview == EducationInfoview.Infoview;
            m_ViewOpen.Update(open);

            // Other districts picked: show the tick at once, and count again without waiting a second.
            if (m_FilterVersion != DistrictFilter.Version)
            {
                m_FilterVersion = DistrictFilter.Version;
                m_Districts.Update();
                m_LastCount = -10f;
            }

            if (m_Pending)
            {
                if (!m_PendingHandle.IsCompleted && ++m_PendingFrames < kMaxPendingFrames)
                    return;
                m_PendingHandle.Complete();
                m_Pending = false;
                for (int i = 0; i < kCounters; i++)
                    m_Values[i].Update(m_Counters[i]);
                m_HasData.Update(true);
                m_Counters.Dispose();
                UpdateDistrictRows();
                m_Districts.Update();
                m_ByDistrict.Dispose();
            }

            float now = UnityEngine.Time.realtimeSinceStartup;
            if (!open || now - m_LastCount < 1f)
                return;
            m_LastCount = now;

            m_Counters = new NativeArray<int>(kCounters, Allocator.Persistent);
            m_ByDistrict = new NativeParallelHashMap<Entity, int4>(m_DistrictQuery.CalculateEntityCount() + 16, Allocator.Persistent);
            KidLookups lookups = KidLookups.Create(this, KidLookups.GetToday(m_TimeQuery, m_SimulationSystem));
            m_Distance.Fill(EntityManager, ref lookups);
            JobHandle handle = new HomesJob
            {
                m_EntityType = GetEntityTypeHandle(),
                m_RenterType = GetBufferTypeHandle<Renter>(true),
                m_Lookups = lookups,
                m_Counters = m_Counters,
                m_ByDistrict = m_ByDistrict,
            }.Schedule(m_HomeQuery, Dependency);
            handle = new SchoolsJob
            {
                m_EntityType = GetEntityTypeHandle(),
                m_Lookups = lookups,
                m_Counters = m_Counters,
            }.Schedule(m_SchoolQuery, handle);
            handle = new HomelessJob
            {
                m_HomelessType = GetComponentTypeHandle<Game.Citizens.HomelessHousehold>(true),
                m_MemberType = GetBufferTypeHandle<Game.Citizens.HouseholdCitizen>(true),
                m_Lookups = lookups,
                m_Counters = m_Counters,
            }.Schedule(m_HomelessQuery, handle);
            handle = new WorkplacesJob
            {
                m_EntityType = GetEntityTypeHandle(),
                m_RenterType = GetBufferTypeHandle<Renter>(true),
                m_Lookups = lookups,
                m_Counters = m_Counters,
            }.Schedule(m_WorkplaceQuery, handle);
            Dependency = handle;
            m_PendingHandle = handle;
            m_Pending = true;
            m_PendingFrames = 0;
        }

        [BurstCompile]
        private struct HomesJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            [ReadOnly] public BufferTypeHandle<Renter> m_RenterType;
            public KidLookups m_Lookups;
            public NativeArray<int> m_Counters;
            public NativeParallelHashMap<Entity, int4> m_ByDistrict;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                BufferAccessor<Renter> renters = chunk.GetBufferAccessor(ref m_RenterType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    KidCounts counts = m_Lookups.CountHome(renters[i]);
                    // The district list covers every home, also the ones the picked districts leave out.
                    int4 eligible = new int4(
                        counts.SchoolAge,
                        counts.GetStudying(2) + counts.GetCandidates(2),
                        counts.GetStudying(3) + counts.GetCandidates(3),
                        counts.GetStudying(4) + counts.GetCandidates(4));
                    if (math.any(eligible != 0))
                    {
                        Entity district = m_Lookups.DistrictOf(entities[i]);
                        m_ByDistrict.TryGetValue(district, out int4 sum);
                        m_ByDistrict[district] = sum + eligible;
                    }
                    if (!m_Lookups.InDistrict(entities[i]))
                        continue;
                    if (m_Lookups.SchoolDistance(entities[i], renters[i], out int distanceChildren) < 0)
                    {
                        m_Counters[kFarHomes]++;
                        m_Counters[kFarChildren] += distanceChildren;
                    }
                    m_Counters[kInSchool] += counts.InSchool;
                    m_Counters[kWithoutPlace] += counts.WithoutPlace;
                    m_Counters[kTooYoung] += counts.TooYoung;
                    m_Counters[kRunningOut] += counts.RunningOut;
                    m_Counters[kMissedTeens] += counts.MissedTeens;
                    m_Counters[kStartingSoon] += counts.StartingSoon;
                    m_Counters[kNotPassedSoon] += counts.NotPassedSoon;
                    for (int level = 2; level <= 4; level++)
                    {
                        m_Counters[Slot(level, lCandidates)] += counts.GetCandidates(level);
                        m_Counters[Slot(level, lResidents)] += counts.GetStudying(level);
                        m_Counters[Slot(level, lOutside)] += counts.GetOutside(level);
                    }
                    for (int education = 0; education < 5; education++)
                    {
                        m_Counters[kWork0 + education] += counts.GetWorkers(education);
                        m_Counters[kOver0 + education] += counts.GetOverqualified(education);
                    }
                    m_Counters[kFarBelow] += counts.FarBelow;
                    if (counts.WithoutPlace > 0)
                        m_Counters[kHomesWithout]++;
                    m_Counters[kMostInOneHome] = math.max(m_Counters[kMostInOneHome], counts.WithoutPlace);
                }
            }
        }

        /// <summary>Workplaces with staff, and those where most of the staff work below their education.</summary>
        [BurstCompile]
        private struct WorkplacesJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            [ReadOnly] public BufferTypeHandle<Renter> m_RenterType;
            public KidLookups m_Lookups;
            public NativeArray<int> m_Counters;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                bool hasRenters = chunk.Has(ref m_RenterType);
                BufferAccessor<Renter> renters = hasRenters ? chunk.GetBufferAccessor(ref m_RenterType) : default;
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (!m_Lookups.InDistrict(entities[i]))
                        continue;
                    KidCounts staff = m_Lookups.CountWorkplace(entities[i], hasRenters ? renters[i] : default, hasRenters);
                    if (staff.Workers == 0)
                        continue;
                    m_Counters[kStaffed]++;
                    if (staff.Overqualified * 2 > staff.Workers)
                        m_Counters[kMostlyOver]++;
                }
            }
        }

        [BurstCompile]
        private struct HomelessJob : IJobChunk
        {
            [ReadOnly] public ComponentTypeHandle<Game.Citizens.HomelessHousehold> m_HomelessType;
            [ReadOnly] public BufferTypeHandle<Game.Citizens.HouseholdCitizen> m_MemberType;
            public KidLookups m_Lookups;
            public NativeArray<int> m_Counters;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                BufferAccessor<Game.Citizens.HouseholdCitizen> members = chunk.GetBufferAccessor(ref m_MemberType);
                NativeArray<Game.Citizens.HomelessHousehold> homeless = chunk.GetNativeArray(ref m_HomelessType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    // They belong to the district of the park or building they're staying at.
                    if (!m_Lookups.InDistrict(homeless[i].m_TempHome))
                        continue;
                    m_Counters[kHomeless] += m_Lookups.CountHomelessSchoolAge(members[i]);
                    m_Counters[kHomelessTeens] += m_Lookups.CountHomelessHighSchoolAge(members[i]);
                }
            }
        }

        [BurstCompile]
        private struct SchoolsJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            public KidLookups m_Lookups;
            public NativeArray<int> m_Counters;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (!m_Lookups.InDistrict(entities[i]))
                        continue;
                    SchoolSeats seats = m_Lookups.CountSchool(entities[i]);
                    if (seats.Level >= 2 && seats.Level <= 4)
                    {
                        int level = seats.Level;
                        m_Counters[Slot(level, lSchools)]++;
                        if (!seats.Working)
                        {
                            m_Counters[Slot(level, lClosed)]++;
                            continue;
                        }
                        m_Counters[Slot(level, lStudents)] += seats.Students;
                        m_Counters[Slot(level, lSeats)] += seats.Capacity;
                        if (seats.Students >= seats.Capacity)
                            m_Counters[Slot(level, lFull)]++;
                        // Students x dropout rate, in thousandths: divided by the students in the UI.
                        m_Counters[Slot(level, lRisk)] += (int)math.round(seats.Students * seats.DropoutRisk * 1000f);
                        continue;
                    }
                    if (!seats.IsElementary)
                        continue;
                    m_Counters[kSchools]++;
                    // Like the game's own Education view, a school that's shut down offers no seats.
                    if (!seats.Working)
                    {
                        m_Counters[kClosedSchools]++;
                        continue;
                    }
                    m_Counters[kStudents] += seats.Students;
                    m_Counters[kLeavingSoon] += seats.LeavingSoon;
                    m_Counters[kSeats] += seats.Capacity;
                    if (seats.Students >= seats.Capacity)
                        m_Counters[kFullSchools]++;
                }
            }
        }
    }
}
