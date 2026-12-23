using System.Collections.Generic;
using Game;
using Game.Buildings;
using Game.Prefabs;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine.Scripting;
using Color = Game.Objects.Color;

namespace Education
{
    /// <summary>
    /// While the Education Planner view is open, puts the cached home and school colors on the
    /// buildings (right after the game's own ObjectColorSystem, so ours are what gets rendered), and
    /// keeps the two home modes from being ticked at the same time.
    /// </summary>
    public partial class EducationColorSystem : GameSystemBase
    {
        private ToolSystem m_ToolSystem;
        private PrefabSystem m_PrefabSystem;
        private EducationColorCacheSystem m_CacheSystem;
        private EntityQuery m_BuildingQuery;
        private EntityQuery m_ExtensionQuery;
        private EntityQuery m_SubObjectQuery;
        private bool m_WasOpen;
        private bool m_MenuPlaced;

        // Which home mode was ticked last frame, to tell which one the player just clicked.
        private bool m_WithoutLast;
        private bool m_AllLast;
        private bool m_DistanceLast;

        // Short-term memory of what the player last had ticked, so reopening the view during a play
        // session picks up where they left off. Never saved: reset whenever a city is loaded.

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_CacheSystem = World.GetOrCreateSystemManaged<EducationColorCacheSystem>();

            m_BuildingQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadWrite<Color>() },
                None = new[]
                {
                    ComponentType.ReadOnly<Game.Common.Owner>(), ComponentType.ReadOnly<Game.Common.Destroyed>(),
                    ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Hidden>(), ComponentType.ReadOnly<Game.Common.Deleted>(),
                },
            });

            // Building upgrades/extensions (a school's extra wing) take the main building's color.
            m_ExtensionQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Common.Owner>(), ComponentType.ReadWrite<Color>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Hidden>(), ComponentType.ReadOnly<Game.Common.Deleted>() },
            });

            // Props and other small objects that sit on a building and take its color.
            m_SubObjectQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Game.Objects.Object>(), ComponentType.ReadOnly<Game.Common.Owner>(), ComponentType.ReadWrite<Color>() },
                None = new[]
                {
                    ComponentType.ReadOnly<Hidden>(), ComponentType.ReadOnly<Game.Common.Deleted>(), ComponentType.ReadOnly<Game.Vehicles.Vehicle>(),
                    ComponentType.ReadOnly<Game.Creatures.Creature>(), ComponentType.ReadOnly<Building>(),
                    ComponentType.ReadOnly<Game.Objects.UtilityObject>(), ComponentType.ReadOnly<Game.Objects.Tree>(),
                },
            });
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            for (int t = 0; t < EducationInfoview.kTabs; t++)
            {
                m_SessionHome[t] = -1;
                m_SessionSchools[t] = -1;
            }
            CurrentTab = 0;
            m_AppliedTab = -1;

            // All vanilla prefabs exist now, and the menu is built when the city finishes loading.
            if (m_MenuPlaced)
                return;
            m_MenuPlaced = true;
            EducationInfoview.PlaceInMenu(World.GetOrCreateSystemManaged<InfoviewInitializeSystem>().infoviews);
        }

        protected override void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            // Unemployment and Employers Info View 1.0.x may have placed themselves after us, one row
            // lower; line everything up again and refresh the menu if anything moved.
            if (EducationInfoview.PlaceInMenu(World.GetOrCreateSystemManaged<InfoviewInitializeSystem>().infoviews))
                RefreshInfoviewMenu();
        }

        /// <summary>Asks the game to send the info view list to the menu again.</summary>
        private void RefreshInfoviewMenu()
        {
            try
            {
                Game.UI.InGame.InfoviewsUISystem ui = World.GetExistingSystemManaged<Game.UI.InGame.InfoviewsUISystem>();
                System.Reflection.FieldInfo field = typeof(Game.UI.InGame.InfoviewsUISystem)
                    .GetField("m_Infoviews", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (ui != null && field != null && field.GetValue(ui) is Colossal.UI.Binding.RawValueBinding binding)
                    binding.Update();
            }
            catch (System.Exception e)
            {
                Mod.log.Warn($"Could not refresh the info view menu: {e.Message}");
            }
        }

        private bool TryGetActive(InfomodePrefab mode, out InfomodeActive active)
        {
            active = default;
            if (mode == null)
                return false;
            Entity entity = m_PrefabSystem.GetEntity(mode);
            if (!EntityManager.HasComponent<InfomodeActive>(entity))
                return false;
            active = EntityManager.GetComponentData<InfomodeActive>(entity);
            return true;
        }

        private void SetActive(InfomodePrefab mode, bool on, int priority)
        {
            if (TryGetActive(mode, out _) != on)
                m_ToolSystem.SetInfomodeActive(mode, on, priority);
        }

        /// <summary>Only one of the elementary home modes at a time: the one just ticked wins.</summary>
        private void KeepOneKidsMode()
        {
            bool without = TryGetActive(EducationInfoview.WithoutPlaceMode, out _);
            bool all = TryGetActive(EducationInfoview.AllKidsMode, out _);
            bool distance = TryGetActive(EducationInfoview.SchoolDistanceMode, out _);
            if ((without ? 1 : 0) + (all ? 1 : 0) + (distance ? 1 : 0) > 1)
            {
                // Keep the one that wasn't on last time (just ticked); if that's unclear, the first.
                bool keepWithout = without && !m_WithoutLast;
                bool keepAll = !keepWithout && all && !m_AllLast;
                bool keepDistance = !keepWithout && !keepAll && distance && !m_DistanceLast;
                if (!keepWithout && !keepAll && !keepDistance)
                {
                    keepWithout = without;
                    keepAll = !without && all;
                    keepDistance = !without && !all;
                }
                if (without && !keepWithout)
                    SetActive(EducationInfoview.WithoutPlaceMode, false, EducationInfoview.WithoutPlacePriority);
                if (all && !keepAll)
                    SetActive(EducationInfoview.AllKidsMode, false, EducationInfoview.AllKidsPriority);
                if (distance && !keepDistance)
                    SetActive(EducationInfoview.SchoolDistanceMode, false, EducationInfoview.SchoolDistancePriority);
                without = keepWithout;
                all = keepAll;
                distance = keepDistance;
            }
            m_WithoutLast = without;
            m_AllLast = all;
            m_DistanceLast = distance;
        }

        // ---------------------------------------------------------------------------------------
        // Tabs. The map legend lists the modes in the tool system's mode list for this view (the same
        // list object the game hands out every time), so a tab keeps only its own modes in that list
        // and switches the other tabs' modes off. The game then rebuilds the legend from the list.
        // ---------------------------------------------------------------------------------------
        public static int CurrentTab { get; private set; }
        private static int s_RequestedTab = -1;
        private int m_AppliedTab = -1;
        private readonly int[] m_SessionHome = { -1, -1, -1, -1, -1 };    // tab 0: KidsMode; others: 0/1; -1 = not set
        private readonly int[] m_SessionSchools = { -1, -1, -1, -1, -1 }; // schools (or workplaces): 0/1; -1 = not set

        /// <summary>Called by the panel's tab buttons.</summary>
        public static void RequestTab(int tab)
        {
            if (tab >= 0 && tab < EducationInfoview.kTabs)
                s_RequestedTab = tab;
        }

        /// <summary>True if the legend's list already holds exactly this tab's modes.</summary>
        private bool ListMatches(List<InfomodeInfo> list, int tab)
        {
            InfomodeInfo[] wanted = EducationInfoview.TabModes(tab);
            if (list.Count != wanted.Length)
                return false;
            for (int i = 0; i < wanted.Length; i++)
            {
                if (list[i].m_Mode != wanted[i].m_Mode)
                    return false;
            }
            return true;
        }

        /// <summary>Puts this tab's modes in the legend; with the view open, switches the others off and this tab's on.</summary>
        private void ApplyTab(int tab, bool open, EducationSettings settings)
        {
            List<InfomodeInfo> list = m_ToolSystem.GetInfomodes(EducationInfoview.Infoview);
            if (list == null)
                return;
            if (open)
            {
                for (int t = 0; t < EducationInfoview.kTabs; t++)
                {
                    if (t == tab)
                        continue;
                    foreach (InfomodeInfo info in EducationInfoview.TabModes(t))
                        SetActive(info.m_Mode, false, info.m_Priority);
                }
            }
            list.Clear();
            list.AddRange(EducationInfoview.TabModes(tab));
            m_AppliedTab = tab;
            CurrentTab = tab;
            if (open)
            {
                StartTab(tab, settings);
                m_ToolSystem.EventInfomodesChanged?.Invoke();
            }
        }

        /// <summary>Ticks a tab's modes the way the player last had them this session, or the defaults.</summary>
        private void StartTab(int tab, EducationSettings settings)
        {
            if (tab == 0)
            {
                EducationColorCacheSystem.KidsMode kids = m_SessionHome[0] >= 0
                    ? (EducationColorCacheSystem.KidsMode)m_SessionHome[0]
                    : settings != null && settings.OpenInMode == StartMode.AllSchoolAge
                        ? EducationColorCacheSystem.KidsMode.AllSchoolAge
                        : EducationColorCacheSystem.KidsMode.WithoutPlace;
                SetActive(EducationInfoview.WithoutPlaceMode, kids == EducationColorCacheSystem.KidsMode.WithoutPlace, EducationInfoview.WithoutPlacePriority);
                SetActive(EducationInfoview.AllKidsMode, kids == EducationColorCacheSystem.KidsMode.AllSchoolAge, EducationInfoview.AllKidsPriority);
                SetActive(EducationInfoview.SchoolDistanceMode, kids == EducationColorCacheSystem.KidsMode.SchoolDistance, EducationInfoview.SchoolDistancePriority);
                bool schools = m_SessionSchools[0] >= 0 ? m_SessionSchools[0] == 1 : settings == null || settings.OpenWithSchools;
                SetActive(EducationInfoview.SchoolsMode, schools, EducationInfoview.SchoolsPriority);
                m_WithoutLast = kids == EducationColorCacheSystem.KidsMode.WithoutPlace;
                m_AllLast = kids == EducationColorCacheSystem.KidsMode.AllSchoolAge;
                m_DistanceLast = kids == EducationColorCacheSystem.KidsMode.SchoolDistance;
                return;
            }
            if (tab == EducationInfoview.WorkersTab)
            {
                SetActive(EducationInfoview.OverqualifiedHomesMode, m_SessionHome[tab] != 0, EducationInfoview.OverqualifiedHomesPriority);
                SetActive(EducationInfoview.OverqualifiedJobsMode, m_SessionSchools[tab] != 0, EducationInfoview.OverqualifiedJobsPriority);
                return;
            }
            int level = EducationInfoview.LevelOfTab(tab);
            SetActive(EducationInfoview.CandidatesModes[level], m_SessionHome[tab] != 0, EducationInfoview.CandidatesPriority(level));
            SetActive(EducationInfoview.LevelSchoolsModes[level], m_SessionSchools[tab] != 0, EducationInfoview.LevelSchoolsPriority(level));
        }

        [Preserve]
        protected override void OnUpdate()
        {
            InfoviewPrefab infoview = EducationInfoview.Infoview;
            bool open = infoview != null && m_ToolSystem.activeInfoview == infoview;
            EducationSettings settings = Mod.Settings;

            // Keep the legend's list on the current tab, also while the view is closed, so opening it
            // switches on only this tab's modes. The game may rebuild the list (after loading a city).
            if (infoview != null)
            {
                if (open && s_RequestedTab >= 0 && s_RequestedTab != CurrentTab)
                {
                    int tab = s_RequestedTab;
                    s_RequestedTab = -1;
                    ApplyTab(tab, true, settings);
                }
                s_RequestedTab = -1;
                List<InfomodeInfo> list = m_ToolSystem.GetInfomodes(infoview);
                if (list != null && !ListMatches(list, CurrentTab))
                    ApplyTab(CurrentTab, false, settings);
            }

            if (!open)
            {
                m_WasOpen = false;
                EducationColorCacheSystem.Active = false;
                return;
            }

            // Opening an info view switches all its modes on (here: the current tab's). Set them to what
            // the player last had this session, or else to what's chosen in the options.
            if (!m_WasOpen)
            {
                m_WasOpen = true;
                StartTab(CurrentTab, settings);
            }
            else if (CurrentTab == 0)
            {
                KeepOneKidsMode();
            }

            EducationColorCacheSystem.Config config = default;
            config.FullKids = settings != null ? settings.FullColorKids : 40;
            config.MinWait = settings != null ? settings.MinWaitDays : 1;
            config.MinPeople = settings != null ? settings.MinPeople : 0;
            config.Districts = DistrictFilter.Version;
            int currentLevel = EducationInfoview.LevelOfTab(CurrentTab);
            config.SchoolsLevel = currentLevel;
            if (CurrentTab == 0)
            {
                if (TryGetActive(EducationInfoview.WithoutPlaceMode, out InfomodeActive withoutActive))
                {
                    config.Kids = EducationColorCacheSystem.KidsMode.WithoutPlace;
                    config.KidsIndex = (byte)withoutActive.m_Index;
                }
                else if (TryGetActive(EducationInfoview.AllKidsMode, out InfomodeActive allActive))
                {
                    config.Kids = EducationColorCacheSystem.KidsMode.AllSchoolAge;
                    config.KidsIndex = (byte)allActive.m_Index;
                }
                else if (TryGetActive(EducationInfoview.SchoolDistanceMode, out InfomodeActive distanceActive))
                {
                    config.Kids = EducationColorCacheSystem.KidsMode.SchoolDistance;
                    config.KidsIndex = (byte)distanceActive.m_Index;
                }
                m_SessionHome[0] = (int)config.Kids;
                if (TryGetActive(EducationInfoview.SchoolsMode, out InfomodeActive schoolsActive))
                {
                    config.SchoolsOn = true;
                    config.SchoolsIndex = (byte)schoolsActive.m_Index;
                }
            }
            else if (CurrentTab == EducationInfoview.WorkersTab)
            {
                if (TryGetActive(EducationInfoview.OverqualifiedHomesMode, out InfomodeActive homesActive))
                {
                    config.Kids = EducationColorCacheSystem.KidsMode.Overqualified;
                    config.KidsIndex = (byte)homesActive.m_Index;
                }
                m_SessionHome[CurrentTab] = config.Kids != EducationColorCacheSystem.KidsMode.None ? 1 : 0;
                if (TryGetActive(EducationInfoview.OverqualifiedJobsMode, out InfomodeActive jobsActive))
                {
                    config.JobsOn = true;
                    config.JobsIndex = (byte)jobsActive.m_Index;
                }
            }
            else
            {
                if (TryGetActive(EducationInfoview.CandidatesModes[currentLevel], out InfomodeActive candidatesActive))
                {
                    config.Kids = EducationColorCacheSystem.KidsMode.Candidates;
                    config.KidsLevel = currentLevel;
                    config.KidsIndex = (byte)candidatesActive.m_Index;
                }
                m_SessionHome[CurrentTab] = config.Kids != EducationColorCacheSystem.KidsMode.None ? 1 : 0;
                if (TryGetActive(EducationInfoview.LevelSchoolsModes[currentLevel], out InfomodeActive levelSchoolsActive))
                {
                    config.SchoolsOn = true;
                    config.SchoolsIndex = (byte)levelSchoolsActive.m_Index;
                }
            }
            m_SessionSchools[CurrentTab] = config.SchoolsOn || config.JobsOn ? 1 : 0;

            if (config.Kids == EducationColorCacheSystem.KidsMode.None && !config.SchoolsOn && !config.JobsOn)
            {
                // Nothing ticked: the game greys out every building on its own.
                EducationColorCacheSystem.Active = false;
                return;
            }

            // The colors are counted about once a second by EducationColorCacheSystem; here they're
            // only copied onto the buildings, which the game repaints every frame.
            EducationColorCacheSystem.Active = true;
            EducationColorCacheSystem.Wanted = config;
            if (!m_CacheSystem.TryGetColors(out NativeParallelHashMap<Entity, Color> cached))
                return;

            JobHandle handle = new ApplyJob
            {
                m_EntityType = GetEntityTypeHandle(),
                m_ColorType = GetComponentTypeHandle<Color>(false),
                m_Cached = cached,
            }.ScheduleParallel(m_BuildingQuery, Dependency);

            CopyOwnerColorJob extensionsJob = new CopyOwnerColorJob
            {
                m_EntityType = GetEntityTypeHandle(),
                m_OwnerType = GetComponentTypeHandle<Game.Common.Owner>(true),
                m_OwnerData = GetComponentLookup<Game.Common.Owner>(true),
                m_BuildingData = GetComponentLookup<Building>(true),
                m_VehicleData = GetComponentLookup<Game.Vehicles.Vehicle>(true),
                m_ColorData = GetComponentLookup<Color>(false),
                m_StopAtBuilding = false,
            };
            handle = extensionsJob.ScheduleParallel(m_ExtensionQuery, handle);

            CopyOwnerColorJob subObjectsJob = extensionsJob;
            subObjectsJob.m_StopAtBuilding = true;
            Dependency = subObjectsJob.ScheduleParallel(m_SubObjectQuery, handle);
            EducationColorCacheSystem.ApplyHandle = Dependency;
        }

        [BurstCompile]
        private struct ApplyJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            public ComponentTypeHandle<Color> m_ColorType;
            [ReadOnly] public NativeParallelHashMap<Entity, Color> m_Cached;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                NativeArray<Color> colors = chunk.GetNativeArray(ref m_ColorType);
                for (int i = 0; i < entities.Length; i++)
                {
                    if (m_Cached.TryGetValue(entities[i], out Color color))
                        colors[i] = color;
                }
            }
        }

        /// <summary>
        /// Gives extensions and sub-objects their building's new color, the same way the game's
        /// ObjectColorSystem does for its own views.
        /// </summary>
        [BurstCompile]
        private struct CopyOwnerColorJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            [ReadOnly] public ComponentTypeHandle<Game.Common.Owner> m_OwnerType;
            [ReadOnly] public ComponentLookup<Game.Common.Owner> m_OwnerData;
            [ReadOnly] public ComponentLookup<Building> m_BuildingData;
            [ReadOnly] public ComponentLookup<Game.Vehicles.Vehicle> m_VehicleData;
            [NativeDisableParallelForRestriction] public ComponentLookup<Color> m_ColorData;

            // Sub-objects stop at the first building above them (which may be an extension);
            // extensions walk up to the main building.
            public bool m_StopAtBuilding;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                NativeArray<Game.Common.Owner> owners = chunk.GetNativeArray(ref m_OwnerType);

                for (int i = 0; i < entities.Length; i++)
                {
                    Entity owner = owners[i].m_Owner;
                    while (m_OwnerData.HasComponent(owner)
                           && !(m_StopAtBuilding && m_BuildingData.HasComponent(owner))
                           && !m_VehicleData.HasComponent(owner))
                    {
                        owner = m_OwnerData[owner].m_Owner;
                    }

                    if (m_BuildingData.HasComponent(owner) && m_ColorData.HasComponent(owner))
                        m_ColorData[entities[i]] = m_ColorData[owner];
                }
            }
        }
    }
}
