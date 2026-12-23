using System;
using Game;
using Game.Buildings;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;
using Color = Game.Objects.Color;

namespace Education
{
    /// <summary>
    /// Works out each home's and school's color for the Education Planner view about once a second,
    /// on worker threads, into a lookup table. The game repaints every building every frame, so
    /// EducationColorSystem copies these cached colors in instead of recounting 60 times a second.
    /// Ticking a mode or changing a color setting recounts at once.
    /// </summary>
    public partial class EducationColorCacheSystem : GameSystemBase
    {
        /// <summary>What homes are colored by: elementary children, or people who could study at a higher level.</summary>
        public enum KidsMode : byte { None, WithoutPlace, AllSchoolAge, Candidates, Overqualified, SchoolDistance }

        /// <summary>"Walking distance to Elementary School" at which a home shows its strongest color.</summary>
        public const int kDistanceFull = 10;
        // Lowest color for -1: low, so small and large penalties look clearly different.
        private const float kDistanceFloor = 0.1f;

        /// <summary>What the colors depend on. A change triggers an immediate recount.</summary>
        public struct Config : IEquatable<Config>
        {
            public KidsMode Kids;
            public byte KidsIndex;   // renderer color slot of the ticked home mode
            public int KidsLevel;    // for Candidates: school level 2-4
            public bool SchoolsOn;
            public int SchoolsLevel; // school level colored by fullness: 1 elementary ... 4 university
            public bool JobsOn;      // workplaces by their share of overqualified employees
            public byte JobsIndex;
            public byte SchoolsIndex;
            public int FullKids;     // kids in one home for the strongest color
            public int MinWait;      // "Hide children waiting under N days" (0 = off)
            public int MinPeople;    // higher tabs and Workers: "Hide homes with fewer than N people" (0 = off)
            public int Districts;    // DistrictFilter.Version: goes up when other districts are picked

            public bool Equals(Config o) =>
                Kids == o.Kids && KidsIndex == o.KidsIndex && KidsLevel == o.KidsLevel && SchoolsOn == o.SchoolsOn
                && SchoolsIndex == o.SchoolsIndex && SchoolsLevel == o.SchoolsLevel && JobsOn == o.JobsOn && JobsIndex == o.JobsIndex
                && FullKids == o.FullKids && MinWait == o.MinWait && MinPeople == o.MinPeople && Districts == o.Districts;
        }

        private const float kRefreshSeconds = 1f;

        // Lowest color for a home with any kid at all, so even one shows clearly.
        public const float kKidFloor = 0.3f;

        // Set by EducationColorSystem every frame the view is open.
        public static bool Active;
        public static Config Wanted;
        // The color system's last copy jobs, which read the current table.
        public static JobHandle ApplyHandle;

        private SimulationSystem m_SimulationSystem;
        private NativeParallelHashMap<Entity, Color> m_Current;
        private NativeParallelHashMap<Entity, Color> m_Next;
        private bool m_HasData;
        private Config m_DataConfig;
        private bool m_Pending;
        private JobHandle m_PendingHandle;
        private Config m_PendingConfig;
        // Background counts get at most this many frames before they're finished on the spot. Unity
        // warns ("JobTempAlloc ... more than the maximum lifespan of 4 frames") when a job's temporary
        // memory lives longer than 4 frames, and a big city can take that long to count.
        private const int kMaxPendingFrames = 3;
        private int m_PendingFrames;
        private float m_LastRefresh = -100f;
        private EntityQuery m_HomeQuery;
        private EntityQuery m_SchoolQuery;
        private EntityQuery m_WorkplaceQuery;

        /// <summary>Any building that may have staff: city services employ directly, others through tenant companies.</summary>
        public static EntityQueryDesc WorkplaceQueryDesc => new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Building>() },
            None = new[]
            {
                ComponentType.ReadOnly<Game.Common.Owner>(), ComponentType.ReadOnly<Game.Common.Destroyed>(),
                ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Game.Common.Deleted>(),
            },
        };
        private EntityQuery m_TimeQuery;
        private SchoolDistanceParams m_Distance;

        /// <summary>The finished table, or false while there is none for the current settings.</summary>
        public bool TryGetColors(out NativeParallelHashMap<Entity, Color> colors)
        {
            colors = m_Current;
            return m_HasData;
        }

        /// <summary>Homes: buildings with apartments (mixed-use included).</summary>
        public static EntityQueryDesc HomeQueryDesc => new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<ResidentialProperty>(), ComponentType.ReadOnly<Renter>() },
            None = new[]
            {
                ComponentType.ReadOnly<Game.Common.Owner>(), ComponentType.ReadOnly<Game.Common.Destroyed>(),
                // Hidden buildings are counted too: the game hides a building for a moment while the
                // mouse is over it, and a count made then would leave it grey for up to a second.
                ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Game.Common.Deleted>(),
            },
        };

        /// <summary>Schools of any level; the counting keeps the elementary ones.</summary>
        public static EntityQueryDesc SchoolQueryDesc => new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Buildings.School>(), ComponentType.ReadOnly<Game.Buildings.Student>() },
            None = new[]
            {
                ComponentType.ReadOnly<Game.Common.Owner>(), ComponentType.ReadOnly<Game.Common.Destroyed>(),
                ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Game.Common.Deleted>(),
            },
        };

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_Current = new NativeParallelHashMap<Entity, Color>(1024, Allocator.Persistent);
            m_Next = new NativeParallelHashMap<Entity, Color>(1024, Allocator.Persistent);
            m_HomeQuery = GetEntityQuery(HomeQueryDesc);
            m_SchoolQuery = GetEntityQuery(SchoolQueryDesc);
            m_WorkplaceQuery = GetEntityQuery(WorkplaceQueryDesc);
            m_TimeQuery = KidLookups.CreateTimeQuery(this);
            m_Distance = SchoolDistanceParams.Create(this);
            KidLookups.Create(this, 0); // declare reads up front
        }

        [Preserve]
        protected override void OnDestroy()
        {
            m_PendingHandle.Complete();
            ApplyHandle.Complete();
            m_Current.Dispose();
            m_Next.Dispose();
            base.OnDestroy();
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_PendingHandle.Complete();
            m_Pending = false;
            m_HasData = false;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (!Active)
            {
                // View closed: finish anything running and forget the table.
                if (m_Pending)
                {
                    m_PendingHandle.Complete();
                    m_Pending = false;
                }
                m_HasData = false;
                return;
            }

            if (m_Pending && (m_PendingHandle.IsCompleted || ++m_PendingFrames >= kMaxPendingFrames))
            {
                m_PendingHandle.Complete();
                m_Pending = false;
                Swap(m_PendingConfig);
            }

            float now = UnityEngine.Time.realtimeSinceStartup;
            Config wanted = Wanted;
            if (!m_HasData || !m_DataConfig.Equals(wanted))
            {
                // New modes or settings: recount now so the map is right on the next frame.
                if (m_Pending)
                {
                    m_PendingHandle.Complete();
                    m_Pending = false;
                }
                JobHandle handle = Schedule(wanted);
                handle.Complete();
                Swap(wanted);
                m_LastRefresh = now;
            }
            else if (!m_Pending && now - m_LastRefresh >= kRefreshSeconds)
            {
                // Same settings: refresh in the background and switch over when it's done.
                m_PendingHandle = Schedule(wanted);
                m_PendingConfig = wanted;
                m_Pending = true;
                m_PendingFrames = 0;
                m_LastRefresh = now;
            }
        }

        private void Swap(Config config)
        {
            NativeParallelHashMap<Entity, Color> old = m_Current;
            m_Current = m_Next;
            m_Next = old;
            m_DataConfig = config;
            m_HasData = true;
        }

        private JobHandle Schedule(Config config)
        {
            // The table being refilled may still be read by last frame's copy jobs.
            ApplyHandle.Complete();
            int capacity = m_WorkplaceQuery.CalculateEntityCount() + 256;
            if (m_Next.Capacity < capacity)
                m_Next.Capacity = capacity;
            m_Next.Clear();

            NativeParallelHashMap<Entity, Color>.ParallelWriter writer = m_Next.AsParallelWriter();
            KidLookups lookups = KidLookups.Create(this, KidLookups.GetToday(m_TimeQuery, m_SimulationSystem));
            lookups.MinWaitDays = config.MinWait;
            m_Distance.Fill(EntityManager, ref lookups);
            JobHandle handle = Dependency;
            if (config.Kids != KidsMode.None)
            {
                handle = new HomesJob
                {
                    m_EntityType = GetEntityTypeHandle(),
                    m_RenterType = GetBufferTypeHandle<Renter>(true),
                    m_Lookups = lookups,
                    m_Config = config,
                    m_Out = writer,
                }.ScheduleParallel(m_HomeQuery, handle);
            }
            if (config.SchoolsOn)
            {
                handle = new SchoolsJob
                {
                    m_EntityType = GetEntityTypeHandle(),
                    m_Lookups = lookups,
                    m_ColorIndex = config.SchoolsIndex,
                    m_Level = config.SchoolsLevel,
                    m_Out = writer,
                }.ScheduleParallel(m_SchoolQuery, handle);
            }
            if (config.JobsOn)
            {
                handle = new JobsJob
                {
                    m_EntityType = GetEntityTypeHandle(),
                    m_RenterType = GetBufferTypeHandle<Renter>(true),
                    m_Lookups = lookups,
                    m_ColorIndex = config.JobsIndex,
                    m_Out = writer,
                }.ScheduleParallel(m_WorkplaceQuery, handle);
            }
            Dependency = handle;
            return handle;
        }

        /// <summary>
        /// Color strength for a home with this many kids: any kid at all shows clearly, and the color
        /// grows until "strongest color at" kids. Measured in kids, not a share, so a tower with 300
        /// kids stands out far more than a house with 2.
        /// </summary>
        public static float KidStrength(int kids, int fullKids)
        {
            if (kids <= 0)
                return 0f;
            float t = math.saturate((float)kids / math.max(1, fullKids));
            return kKidFloor + (1f - kKidFloor) * t;
        }

        private static Color MakeColor(byte index, float t) =>
            new Color(index, (byte)math.clamp((int)math.round(t * 255f), 0, 255));

        [BurstCompile]
        private struct HomesJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            [ReadOnly] public BufferTypeHandle<Renter> m_RenterType;
            public KidLookups m_Lookups;
            public Config m_Config;
            public NativeParallelHashMap<Entity, Color>.ParallelWriter m_Out;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                BufferAccessor<Renter> renters = chunk.GetBufferAccessor(ref m_RenterType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (!m_Lookups.InDistrict(entities[i]))
                        continue; // outside the picked districts: the game's grey
                    if (m_Config.Kids == KidsMode.SchoolDistance)
                    {
                        // Only homes the game marks down for it: positive or none isn't called out.
                        int factor = m_Lookups.SchoolDistance(entities[i], renters[i], out _);
                        if (factor < 0)
                            m_Out.TryAdd(entities[i], MakeColor(m_Config.KidsIndex,
                                kDistanceFloor + (1f - kDistanceFloor) * math.saturate((-factor - 1) / (float)(kDistanceFull - 1))));
                        continue;
                    }
                    KidCounts counts = m_Lookups.CountHome(renters[i]);
                    // "Without a place" leaves out children only just of school age, if the filter is on.
                    int kids = m_Config.Kids == KidsMode.WithoutPlace ? counts.WaitingLong
                        : m_Config.Kids == KidsMode.Candidates ? counts.GetCandidates(m_Config.KidsLevel)
                        : m_Config.Kids == KidsMode.Overqualified ? counts.Overqualified
                        : counts.SchoolAge;
                    if (kids <= 0)
                        continue; // no kids: the game's grey
                    // Higher tabs and Workers: a person or two per home is the simulation's normal churn.
                    if ((m_Config.Kids == KidsMode.Candidates || m_Config.Kids == KidsMode.Overqualified) && kids < m_Config.MinPeople)
                        continue;
                    m_Out.TryAdd(entities[i], MakeColor(m_Config.KidsIndex, KidStrength(kids, m_Config.FullKids)));
                }
            }
        }

        /// <summary>Workplaces colored by the share of their employees who work below their education.</summary>
        [BurstCompile]
        private struct JobsJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            [ReadOnly] public BufferTypeHandle<Renter> m_RenterType;
            public KidLookups m_Lookups;
            public byte m_ColorIndex;
            public NativeParallelHashMap<Entity, Color>.ParallelWriter m_Out;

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
                    if (staff.Workers == 0 || staff.Overqualified == 0)
                        continue;
                    float share = (float)staff.Overqualified / staff.Workers;
                    m_Out.TryAdd(entities[i], MakeColor(m_ColorIndex, kKidFloor + (1f - kKidFloor) * share));
                }
            }
        }

        [BurstCompile]
        private struct SchoolsJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            public KidLookups m_Lookups;
            public byte m_ColorIndex;
            public int m_Level;
            public NativeParallelHashMap<Entity, Color>.ParallelWriter m_Out;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (!m_Lookups.InDistrict(entities[i]))
                        continue;
                    SchoolSeats seats = m_Lookups.CountSchool(entities[i]);
                    if (seats.Level != m_Level)
                        continue;
                    // A school the game has shut down offers no seats: shown as full.
                    float t = seats.Working ? math.saturate(seats.Fill) : 1f;
                    m_Out.TryAdd(entities[i], MakeColor(m_ColorIndex, t));
                }
            }
        }
    }
}
