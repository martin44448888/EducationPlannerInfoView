using Colossal.IO.AssetDatabase;
using Game.Input;
using Game.Modding;
using Game.Settings;

namespace Education
{
    /// <summary>The home mode the view opens in after loading a city.</summary>
    public enum StartMode
    {
        WithoutPlace, // kids without a school place
        AllSchoolAge, // all school-age kids
    }

    /// <summary>
    /// Options page for the mod (Options > Education Planner Info View in the game's menu).
    /// Values are read live, so changes show up the next frame.
    /// </summary>
    /// <remarks>
    /// The class name must be unique among all mods: the game saves a changed option by looking up
    /// the settings class by its type name, so a plain "Setting" could find another mod's settings.
    /// </remarks>
    // Saved as ModsSettings/Education/Education.coc in the game's user folder.
    [FileLocation("ModsSettings/" + nameof(Education) + "/" + nameof(Education))]
    [SettingsUITabOrder(kSection, kGuideSection)]
    [SettingsUIGroupOrder(kGroupOpening, kGroupColors, kGroupLines, kGroupHover, kGroupDeveloper, kGuideColors, kGuideMisc)]
    [SettingsUIShowGroupName(kGroupOpening, kGroupColors, kGroupLines, kGroupHover, kGroupDeveloper, kGuideColors, kGuideMisc)]
    [SettingsUIKeyboardAction(kToggleViewAction, ActionType.Button, usages: new[] { Usages.kDefaultUsage, Usages.kToolUsage })]
    public class EducationSettings : ModSetting
    {
        public const string kSection = "Main";
        public const string kToggleViewAction = "ToggleEducationView";
        public const string kGroupOpening = "Opening";
        public const string kGroupColors = "Colors";
        public const string kGroupHover = "Hover";
        public const string kGroupLines = "SchoolLines";
        public const string kGroupDeveloper = "Developer";

        public const string kGuideSection = "Guide";
        public const string kGuideColors = "GuideColors";
        public const string kGuideMisc = "GuideMisc";

        /// <summary>Range of the "strongest color at" setting, in kids per home.</summary>
        public const int kMinFullKids = 5, kMaxFullKids = 200, kFullKidsStep = 5;

        /// <summary>Most days the "Hide children waiting under" filter goes to: a child has 11 days of school age.</summary>
        public const int kMaxMinWait = 10;

        /// <summary>Most people the "Hide homes with fewer than" filter goes to.</summary>
        public const int kMaxMinPeople = 20;

        public EducationSettings(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        /// <summary>Key that opens or closes the view. Unassigned by default; players pick their own.</summary>
        [SettingsUISection(kSection, kGroupOpening)]
        [SettingsUIKeyboardBinding(BindingKeyboard.None, kToggleViewAction)]
        public ProxyBinding ToggleViewKey { get; set; }

        /// <summary>One-click button for the view in the top-left button row. Off by default.</summary>
        [SettingsUISection(kSection, kGroupOpening)]
        public bool ShowTopButton { get; set; }

        [SettingsUISection(kSection, kGroupOpening)]
        public StartMode OpenInMode { get; set; }

        [SettingsUISection(kSection, kGroupOpening)]
        public bool OpenWithSchools { get; set; }

        /// <summary>Number of kids in one home that gives the strongest color.</summary>
        [SettingsUISection(kSection, kGroupColors)]
        [SettingsUISlider(min = kMinFullKids, max = kMaxFullKids, step = kFullKidsStep, unit = "integer")]
        public int FullColorKids { get; set; }

        /// <summary>Children without a place are only colored after waiting this many days (0 = off).</summary>
        [SettingsUISection(kSection, kGroupColors)]
        [SettingsUISlider(min = 0, max = kMaxMinWait, step = 1, unit = "integer")]
        public int MinWaitDays { get; set; }

        /// <summary>Lines from a selected school to its students' homes, or from a home to its children's schools.</summary>
        [SettingsUISection(kSection, kGroupLines)]
        public bool ShowCommuteLines { get; set; }

        [SettingsUISection(kSection, kGroupLines)]
        public bool AnimateCommuteLines { get; set; }

        /// <summary>Clicking a building draws its lines but keeps the game's building panel closed. Off by default.</summary>
        [SettingsUISection(kSection, kGroupLines)]
        public bool HideBuildingPanel { get; set; }

        /// <summary>Only the busiest routes are drawn, so a big school stays readable.</summary>
        [SettingsUISection(kSection, kGroupLines)]
        [SettingsUISlider(min = 10, max = 300, step = 10, unit = "integer")]
        public int MaxCommuteLines { get; set; }

        /// <summary>
        /// High school, college, university and Workers tabs: homes with fewer than this many people
        /// of the colored kind stay grey (0 = off).
        /// </summary>
        [SettingsUISection(kSection, kGroupColors)]
        [SettingsUISlider(min = 0, max = kMaxMinPeople, step = 1, unit = "integer")]
        public int MinPeople { get; set; }

        [SettingsUISection(kSection, kGroupHover)]
        public bool ShowHoverReadout { get; set; }

        /// <summary>While the view is open, show only the address and this mod's lines in the tooltip.</summary>
        [SettingsUISection(kSection, kGroupHover)]
        public bool HoverReadoutOnly { get; set; }

        /// <summary>Explanations that pop up over the view's panel and map legend. On by default.</summary>
        [SettingsUISection(kSection, kGroupHover)]
        public bool ShowPanelTooltips { get; set; }

        /// <summary>Puts every option back to its default and saves right away, after confirmation.</summary>
        [SettingsUISection(kSection, kGroupDeveloper)]
        [SettingsUIButton]
        [SettingsUIConfirmation]
        public bool ResetToDefaults
        {
            set
            {
                SetDefaults();
                ResetKeyBindings();
                ApplyAndSave();
            }
        }

        // Guide blocks: read-only, so they aren't saved. The text is the option's label in LocaleEN.
        [SettingsUISection(kGuideSection, kGuideColors)]
        [SettingsUIMultilineText]
        public string GuideColors1 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideColors)]
        [SettingsUIMultilineText]
        public string GuideColors2 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideColors)]
        [SettingsUIMultilineText]
        public string GuideColors3 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideMisc)]
        [SettingsUIMultilineText]
        public string GuideMisc1 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideMisc)]
        [SettingsUIMultilineText]
        public string GuideMisc2 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideMisc)]
        [SettingsUIMultilineText]
        public string GuideMisc3 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideMisc)]
        [SettingsUIMultilineText]
        public string GuideMisc4 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideMisc)]
        [SettingsUIMultilineText]
        public string GuideMisc5 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideMisc)]
        [SettingsUIMultilineText]
        public string GuideMisc6 => string.Empty;

        [SettingsUISection(kGuideSection, kGuideMisc)]
        [SettingsUIMultilineText]
        public string GuideMisc7 => string.Empty;

        public override void SetDefaults()
        {
            ShowTopButton = false;
            OpenInMode = StartMode.WithoutPlace;
            OpenWithSchools = true;
            FullColorKids = 40;
            MinWaitDays = 1;
            MinPeople = 0;
            ShowCommuteLines = true;
            AnimateCommuteLines = true;
            HideBuildingPanel = false;
            MaxCommuteLines = 50;
            ShowHoverReadout = true;
            HoverReadoutOnly = false;
            ShowPanelTooltips = true;
        }
    }
}
