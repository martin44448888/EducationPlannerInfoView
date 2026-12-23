using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Prefabs;
using UnityEngine;

namespace Education
{
    /// <summary>
    /// Creates the "Education Planner" info view in the game's info view menu. Its modes are
    /// checkboxes in the view's panel:
    ///  - Kids without a school place: homes colored by how many of their kids are old enough for
    ///    elementary school but not in one.
    ///  - All school-age kids: homes colored by how many kids are old enough for elementary school,
    ///    in one or not. Only one of these two can be ticked at a time (EducationColorSystem).
    ///  - Elementary schools: schools colored by how full they are.
    /// </summary>
    public static class EducationInfoview
    {
        // The game's own view is already called "Education", and prefab names must be unique.
        public const string InfoviewName = "EducationPlanner";

        public const string WithoutPlaceModeName = "EducationKidsWithoutPlace";
        public const string AllKidsModeName = "EducationKidsAll";
        public const string SchoolsModeName = "EducationElementarySchools";
        public const int WithoutPlacePriority = 1, AllKidsPriority = 2, SchoolsPriority = 3;
        // Homes whose happiness panel shows a negative "Walking distance to Elementary School".
        public const string SchoolDistanceModeName = "EducationSchoolDistance";
        public const int SchoolDistancePriority = 4;
        public static BuildingStatusInfomodePrefab SchoolDistanceMode { get; private set; }
        // Teal: clear of the schools' green-yellow-red, which share the map with it.
        // Pale at -1, bright in the middle, deep and dark at -10 or worse.
        private static readonly Color kDistanceMedium = new Color(0.10f, 0.78f, 0.76f);
        private static readonly Color kDistanceHigh = new Color(0.00f, 0.26f, 0.34f);

        // Tabs in the view's panel: 0 elementary, 1 high school, 2 college, 3 university. Each tab
        // shows only its own modes in the map legend (see EducationColorSystem.ApplyTab).
        public const int kTabs = 5;
        /// <summary>The Workers tab: people working in jobs below their education.</summary>
        public const int WorkersTab = 4;
        /// <summary>The school level of a tab (1-4), or 0 for the Workers tab.</summary>
        public static int LevelOfTab(int tab) => tab >= 0 && tab < WorkersTab ? tab + 1 : 0;
        public static readonly string[] LevelNames = { "", "Elementary school", "High school", "College", "University" };
        private static readonly string[] kLevelKeys = { "", "Elementary", "HighSchool", "College", "University" };

        // Higher levels (index = school level 2..4): homes with people who could study at that level
        // but don't, and the schools of that level by how full they are.
        public static readonly BuildingStatusInfomodePrefab[] CandidatesModes = new BuildingStatusInfomodePrefab[5];
        public static readonly BuildingStatusInfomodePrefab[] LevelSchoolsModes = new BuildingStatusInfomodePrefab[5];
        public static string CandidatesModeName(int level) => "EducationCandidates" + kLevelKeys[level];
        public static string LevelSchoolsModeName(int level) => "Education" + kLevelKeys[level] + "Schools";
        public static int CandidatesPriority(int level) => 10 * (level - 1) + 1;
        public static int LevelSchoolsPriority(int level) => 10 * (level - 1) + 2;

        // Workers tab: homes with residents working below their education, and workplaces by the share
        // of their employees who are.
        public const string OverqualifiedHomesModeName = "EducationOverqualifiedHomes";
        public const string OverqualifiedJobsModeName = "EducationOverqualifiedJobs";
        public const int OverqualifiedHomesPriority = 41, OverqualifiedJobsPriority = 42;
        public static BuildingStatusInfomodePrefab OverqualifiedHomesMode { get; private set; }
        public static BuildingStatusInfomodePrefab OverqualifiedJobsMode { get; private set; }
        private static readonly Color kJobsMedium = new Color(0.98f, 0.55f, 0.15f);
        private static readonly Color kJobsHigh = new Color(0.85f, 0.18f, 0.10f);

        /// <summary>The modes of a tab, with their legend priorities.</summary>
        public static InfomodeInfo[] TabModes(int tab)
        {
            if (tab == WorkersTab)
            {
                return new[]
                {
                    new InfomodeInfo { m_Mode = OverqualifiedHomesMode, m_Priority = OverqualifiedHomesPriority },
                    new InfomodeInfo { m_Mode = OverqualifiedJobsMode, m_Priority = OverqualifiedJobsPriority },
                };
            }
            if (tab <= 0)
            {
                return new[]
                {
                    new InfomodeInfo { m_Mode = WithoutPlaceMode, m_Priority = WithoutPlacePriority },
                    new InfomodeInfo { m_Mode = AllKidsMode, m_Priority = AllKidsPriority },
                    new InfomodeInfo { m_Mode = SchoolDistanceMode, m_Priority = SchoolDistancePriority },
                    new InfomodeInfo { m_Mode = SchoolsMode, m_Priority = SchoolsPriority },
                };
            }
            int level = LevelOfTab(tab);
            return new[]
            {
                new InfomodeInfo { m_Mode = CandidatesModes[level], m_Priority = CandidatesPriority(level) },
                new InfomodeInfo { m_Mode = LevelSchoolsModes[level], m_Priority = LevelSchoolsPriority(level) },
            };
        }

        /// <summary>Which tab a mode belongs to, or -1 if it isn't one of ours.</summary>
        public static int TabOf(InfomodePrefab mode)
        {
            if (mode == null)
                return -1;
            if (mode == WithoutPlaceMode || mode == AllKidsMode || mode == SchoolsMode || mode == SchoolDistanceMode)
                return 0;
            if (mode == OverqualifiedHomesMode || mode == OverqualifiedJobsMode)
                return WorkersTab;
            for (int level = 2; level <= 4; level++)
            {
                if (mode == CandidatesModes[level] || mode == LevelSchoolsModes[level])
                    return level - 1;
            }
            return -1;
        }

        // Not real BuildingStatusType values: the game's ObjectColorSystem ignores unknown types and
        // leaves these buildings to EducationColorSystem. Unemployment Info View uses 1001-1005 and
        // Employers Info View 1101-1108, so all three can be installed together.
        private const int kFirstType = 1201;

        // Lighter, greyer start of each scale for a home with only a kid or two.
        private static readonly Color kNeutral = new Color(0.72f, 0.72f, 0.72f);

        // Kids without a place: magenta to deep purple, which stands out on the grey map and stays
        // clear of the schools' green-yellow-red.
        private static readonly Color kWithoutPlaceHigh = new Color(0.62f, 0.05f, 0.70f);
        private static readonly Color kWithoutPlaceMedium = new Color(0.88f, 0.32f, 0.85f);
        // All school-age kids: light to deep blue.
        private static readonly Color kAllKidsHigh = new Color(0.08f, 0.32f, 0.85f);
        private static readonly Color kAllKidsMedium = new Color(0.30f, 0.62f, 0.95f);
        // Schools: green (plenty of free seats), yellow, red (full).
        public static readonly Color SchoolEmpty = new Color(0.15f, 0.78f, 0.30f);
        public static readonly Color SchoolHalf = new Color(0.98f, 0.84f, 0.15f);
        public static readonly Color SchoolFull = new Color(0.90f, 0.15f, 0.12f);

        // Menu icon: a graduation cap with a schoolbook, in the same colors and layout as the briefcase
        // icons of Unemployment and Employers Info View. Built into the DLL as a data URI, so it shows instantly.
        private const string kIconSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 32 32\"><defs><linearGradient id=\"b\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#c9ecff\"/><stop offset=\"1\" stop-color=\"#8ccdf2\"/></linearGradient><linearGradient id=\"c\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#e3a25a\"/><stop offset=\"1\" stop-color=\"#b8742f\"/></linearGradient><mask id=\"m\"><rect width=\"32\" height=\"32\" fill=\"#fff\"/><rect x=\"16.5\" y=\"15.5\" width=\"15\" height=\"15\" rx=\"2.5\" fill=\"#000\"/></mask></defs><g mask=\"url(#m)\"><path fill=\"url(#b)\" d=\"M14 3 L28 9.5 L14 16 L0.5 9.5 Z\"/><path fill=\"url(#b)\" d=\"M6 13 V19.5 C6 22 10 24 14 24 C18 24 22 22 22 19.5 V13 L14 16.8 Z\"/><path fill=\"none\" stroke=\"#8ccdf2\" stroke-width=\"1.2\" d=\"M24.5 11 V18\"/><circle cx=\"24.5\" cy=\"18.8\" r=\"1.4\" fill=\"#8ccdf2\"/></g><rect fill=\"url(#c)\" x=\"18.5\" y=\"17.5\" width=\"11.5\" height=\"11\" rx=\"1.3\"/><rect fill=\"#8a5420\" opacity=\"0.7\" x=\"20.3\" y=\"17.5\" width=\"1\" height=\"11\"/><rect fill=\"#f6e7c8\" x=\"21.3\" y=\"26.2\" width=\"8.7\" height=\"1.3\"/></svg>";
        public static readonly string DefaultIcon =
            "data:image/svg+xml;base64," + System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(kIconSvg));

        public static InfoviewPrefab Infoview { get; private set; }
        public static BuildingStatusInfomodePrefab WithoutPlaceMode { get; private set; }
        public static BuildingStatusInfomodePrefab AllKidsMode { get; private set; }
        public static BuildingStatusInfomodePrefab SchoolsMode { get; private set; }

        private static BuildingStatusInfomodePrefab CreateMode(string name, int typeOffset, Color low, Color medium, Color high, bool mediumLabel)
        {
            BuildingStatusInfomodePrefab mode = ScriptableObject.CreateInstance<BuildingStatusInfomodePrefab>();
            mode.name = name;
            mode.m_Type = (BuildingStatusType)(kFirstType + typeOffset);
            mode.m_Range = new Bounds1(0f, 1f);
            mode.m_Steps = 11;
            mode.m_LegendType = GradientLegendType.Gradient;
            mode.m_LowLabelId = name + "Low";
            mode.m_MediumLabelId = mediumLabel ? name + "Medium" : null;
            mode.m_HighLabelId = name + "High";
            mode.m_Low = low;
            mode.m_Medium = medium;
            mode.m_High = high;
            return mode;
        }

        public static void Register(PrefabSystem prefabSystem)
        {
            if (Infoview != null)
                return;

            WithoutPlaceMode = CreateMode(WithoutPlaceModeName, 0, Color.Lerp(kNeutral, kWithoutPlaceMedium, 0.45f), kWithoutPlaceMedium, kWithoutPlaceHigh, false);
            AllKidsMode = CreateMode(AllKidsModeName, 1, Color.Lerp(kNeutral, kAllKidsMedium, 0.45f), kAllKidsMedium, kAllKidsHigh, false);
            SchoolsMode = CreateMode(SchoolsModeName, 2, SchoolEmpty, SchoolHalf, SchoolFull, false);
            SchoolDistanceMode = CreateMode(SchoolDistanceModeName, 11, Color.Lerp(kNeutral, kDistanceMedium, 0.25f), kDistanceMedium, kDistanceHigh, false);
            OverqualifiedHomesMode = CreateMode(OverqualifiedHomesModeName, 9, Color.Lerp(kNeutral, kWithoutPlaceMedium, 0.45f), kWithoutPlaceMedium, kWithoutPlaceHigh, false);
            OverqualifiedJobsMode = CreateMode(OverqualifiedJobsModeName, 10, Color.Lerp(kNeutral, kJobsMedium, 0.45f), kJobsMedium, kJobsHigh, false);
            for (int level = 2; level <= 4; level++)
            {
                CandidatesModes[level] = CreateMode(CandidatesModeName(level), 1 + level, Color.Lerp(kNeutral, kAllKidsMedium, 0.45f), kAllKidsMedium, kAllKidsHigh, false);
                LevelSchoolsModes[level] = CreateMode(LevelSchoolsModeName(level), 4 + level, SchoolEmpty, SchoolHalf, SchoolFull, false);
            }

            InfoviewPrefab view = ScriptableObject.CreateInstance<InfoviewPrefab>();
            view.name = InfoviewName;
            view.m_IconPath = DefaultIcon;
            view.m_Priority = 1003;
            view.m_Group = 0;
            List<InfomodeInfo> all = new List<InfomodeInfo>();
            for (int tab = 0; tab < kTabs; tab++)
                all.AddRange(TabModes(tab));
            view.m_Infomodes = all.ToArray();

            foreach (InfomodeInfo info in all)
            {
                if (!prefabSystem.AddPrefab(info.m_Mode))
                    Mod.log.Error($"Could not add infomode prefab {info.m_Mode.name}");
            }
            if (!prefabSystem.AddPrefab(view))
                Mod.log.Error("Could not add the Education Planner info view prefab");

            Infoview = view;
            Mod.log.Info("Registered the Education Planner info view");
        }

        // Our own row at the bottom of the info view menu, shared by all of martin4444's info view
        // mods, so the vanilla rows don't grow wider with every view we add. Each has a fixed place in it.
        // Unemployment and Employers 1.0.x list "Education" as the third view (the game's own view has
        // that name), so this mod also lines the other two up on its row once loading is done; see
        // EducationColorSystem.
        public static readonly string[] OurViews = { "Unemployment", "Employers", InfoviewName };
        private const int kPlaceInRow = 3; // Unemployment 1, Employers 2, Education 3

        /// <summary>The group number of the row below all of the game's rows, or null if there are no other views.</summary>
        public static int? OurRow(IEnumerable<InfoviewPrefab> allInfoviews)
        {
            int lastGroup = int.MinValue;
            foreach (InfoviewPrefab view in allInfoviews)
            {
                if (view == null || System.Array.IndexOf(OurViews, view.name) >= 0)
                    continue;
                lastGroup = System.Math.Max(lastGroup, view.m_Group);
            }
            return lastGroup == int.MinValue ? (int?)null : lastGroup + 1;
        }

        /// <summary>
        /// Puts our icon, and those of Unemployment and Employers Info View if installed, in our own
        /// row below all of the game's rows. Returns true if anything moved.
        /// </summary>
        public static bool PlaceInMenu(IEnumerable<InfoviewPrefab> allInfoviews)
        {
            if (Infoview == null)
                return false;
            List<InfoviewPrefab> views = new List<InfoviewPrefab>(allInfoviews);
            int? row = OurRow(views);
            if (row == null)
            {
                Mod.log.Warn("Found no other info views; leaving the icon where it is");
                return false;
            }

            bool moved = false;
            if (Infoview.m_Group != row.Value || Infoview.m_Priority != kPlaceInRow)
            {
                Infoview.m_Group = row.Value;
                Infoview.m_Priority = kPlaceInRow;
                moved = true;
            }
            foreach (InfoviewPrefab view in views)
            {
                if (view != null && view != Infoview && System.Array.IndexOf(OurViews, view.name) >= 0 && view.m_Group != row.Value)
                {
                    view.m_Group = row.Value;
                    moved = true;
                }
            }
            if (moved)
                Mod.log.Info($"Placed our info views in their own menu row (group {row.Value})");
            return moved;
        }
    }
}
