using Colossal.UI.Binding;
using Game.Tools;
using Game.UI;
using Unity.Entities;
using UnityEngine.Scripting;

namespace Education
{
    /// <summary>
    /// C# side of UI/Education.mjs for everything but the panel numbers: the optional top-left
    /// button and keyboard shortcut that open or close the view, the tooltip filter option, and the
    /// "strongest color at" slider in the panel.
    /// </summary>
    public partial class EducationUISystem : UISystemBase
    {
        public const string kGroup = EducationStatsSystem.kGroup;

        private ToolSystem m_ToolSystem;
        private ValueBinding<bool> m_ShowTopButton;
        private ValueBinding<bool> m_HoverReadoutOnly;
        private ValueBinding<bool> m_PanelTooltips;
        private ValueBinding<int> m_FullKids;
        private ValueBinding<int> m_MinWait;
        private ValueBinding<bool> m_HideBuildingPanel;
        private ValueBinding<int> m_Tab;
        private ValueBinding<int> m_MinPeople;
        private Game.UI.InGame.SelectedInfoUISystem m_SelectedInfoUISystem;
        private ToolRaycastSystem m_ToolRaycastSystem;
        private Entity m_LastSelected;
        private Entity m_RevealFor;     // clicked twice: show this building's panel after all
        private bool m_HadSelection;
        private float m_ReopenUntil = -1f;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            AddBinding(m_ShowTopButton = new ValueBinding<bool>(kGroup, "showTopButton", false));
            AddBinding(m_HoverReadoutOnly = new ValueBinding<bool>(kGroup, "hoverReadoutOnly", false));
            AddBinding(m_PanelTooltips = new ValueBinding<bool>(kGroup, "panelTooltips", true));
            AddBinding(new TriggerBinding(kGroup, "toggleView", ToggleView));

            // "Strongest color at" slider in the view's panel: the same option as on the options page.
            AddBinding(m_FullKids = new ValueBinding<int>(kGroup, "fullKids", 40));
            AddBinding(new TriggerBinding<int>(kGroup, "setFullKids", SetFullKids));

            // "Hide children waiting under N days" slider: the same option as on the options page.
            AddBinding(m_MinWait = new ValueBinding<int>(kGroup, "minWait", 1));
            AddBinding(new TriggerBinding<int>(kGroup, "setMinWait", SetMinWait));

            AddBinding(m_HideBuildingPanel = new ValueBinding<bool>(kGroup, "hideBuildingPanel", false));

            // "Hide homes with fewer than N people" slider on the higher tabs and Workers.
            AddBinding(m_MinPeople = new ValueBinding<int>(kGroup, "minPeople", 0));
            AddBinding(new TriggerBinding<int>(kGroup, "setMinPeople", SetMinPeople));

            // Tabs at the top of the panel: 0 elementary, 1 high school, 2 college, 3 university.
            AddBinding(m_Tab = new ValueBinding<int>(kGroup, "tab", 0));
            AddBinding(new TriggerBinding<int>(kGroup, "setTab", EducationColorSystem.RequestTab));
            m_SelectedInfoUISystem = World.GetOrCreateSystemManaged<Game.UI.InGame.SelectedInfoUISystem>();
            m_ToolRaycastSystem = World.GetOrCreateSystemManaged<ToolRaycastSystem>();
        }

        [Preserve]
        protected override void OnUpdate()
        {
            base.OnUpdate();
            EducationSettings settings = Mod.Settings;
            bool open = EducationInfoview.Infoview != null && m_ToolSystem.activeInfoview == EducationInfoview.Infoview;

            if (Mod.ToggleViewAction != null && Mod.ToggleViewAction.WasPerformedThisFrame())
                ToggleView();

            m_ShowTopButton.Update(settings != null && settings.ShowTopButton);
            m_HoverReadoutOnly.Update(open && settings != null && settings.HoverReadoutOnly && settings.ShowHoverReadout);
            // The map legend is shared by all info views, so this is only ever off while ours is open.
            m_PanelTooltips.Update(!open || settings == null || settings.ShowPanelTooltips);
            m_FullKids.Update(settings != null ? settings.FullColorKids : 40);
            m_MinWait.Update(settings != null ? settings.MinWaitDays : 1);
            UpdateBuildingPanel(open, settings);
            m_Tab.Update(EducationColorSystem.CurrentTab);
            m_MinPeople.Update(settings != null ? settings.MinPeople : 0);
        }

        /// <summary>
        /// Optional: while the view is open, clicking a building selects it and draws its school trip
        /// lines, but keeps the game's building panel closed so it doesn't cover the map. Clicking the
        /// same building again opens its panel after all.
        /// </summary>
        private void UpdateBuildingPanel(bool open, EducationSettings settings)
        {
            bool option = settings != null && settings.HideBuildingPanel;
            Entity selected = m_SelectedInfoUISystem.selectedEntity;

            // With the panel hidden, the game's Escape closes the whole view. While a building is
            // selected, Escape should only clear the selection (and its lines), like the game's own
            // panel does: so clear it, and if the game closes the view for the same key press, reopen it.
            float now = UnityEngine.Time.realtimeSinceStartup;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (m_HadSelection && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                m_SelectedInfoUISystem.SetSelection(Entity.Null);
                m_ReopenUntil = now + 0.3f;
            }
            if (!open && now < m_ReopenUntil && EducationInfoview.Infoview != null)
            {
                m_ToolSystem.infoview = EducationInfoview.Infoview;
                m_ReopenUntil = -1f;
                open = true;
            }

            // A second click on the building that's already selected opens its panel.
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (open && option && selected != Entity.Null && selected == m_LastSelected && selected != m_RevealFor
                && mouse != null && mouse.leftButton.wasPressedThisFrame && IsUnderMouse(selected))
                m_RevealFor = selected;
            if (selected != m_RevealFor)
                m_RevealFor = Entity.Null;
            m_LastSelected = selected;

            bool hide = open && option && selected != m_RevealFor;
            m_HideBuildingPanel.Update(hide);
            m_HadSelection = hide && selected != Entity.Null;
        }

        private bool IsUnderMouse(Entity selected)
        {
            if (!m_ToolRaycastSystem.GetRaycastResult(out Game.Common.RaycastResult result))
                return false;
            Entity hit = result.m_Owner;
            if (hit == selected)
                return true;
            // An extension (a school's wing) belongs to the selected main building.
            return EntityManager.HasComponent<Game.Common.Owner>(hit)
                && EntityManager.GetComponentData<Game.Common.Owner>(hit).m_Owner == selected;
        }

        private void SetFullKids(int kids)
        {
            EducationSettings settings = Mod.Settings;
            if (settings == null)
                return;
            int value = System.Math.Max(EducationSettings.kMinFullKids, System.Math.Min(EducationSettings.kMaxFullKids, kids));
            if (settings.FullColorKids == value)
                return;
            settings.FullColorKids = value;
            settings.ApplyAndSave();
        }

        private void SetMinWait(int days)
        {
            EducationSettings settings = Mod.Settings;
            if (settings == null)
                return;
            int value = System.Math.Max(0, System.Math.Min(EducationSettings.kMaxMinWait, days));
            if (settings.MinWaitDays == value)
                return;
            settings.MinWaitDays = value;
            settings.ApplyAndSave();
        }

        private void SetMinPeople(int people)
        {
            EducationSettings settings = Mod.Settings;
            if (settings == null)
                return;
            int value = System.Math.Max(0, System.Math.Min(EducationSettings.kMaxMinPeople, people));
            if (settings.MinPeople == value)
                return;
            settings.MinPeople = value;
            settings.ApplyAndSave();
        }

        private void ToggleView()
        {
            if (EducationInfoview.Infoview == null)
                return;
            bool open = m_ToolSystem.activeInfoview == EducationInfoview.Infoview;
            m_ToolSystem.infoview = open ? null : EducationInfoview.Infoview;
        }
    }
}
