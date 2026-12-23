using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.Prefabs;
using Game.Rendering;
using Game.SceneFlow;

namespace Education
{
    public class Mod : IMod
    {
        public static ILog log = LogManager.GetLogger($"{nameof(Education)}.{nameof(Mod)}").SetShowsErrorsInUI(false);

        /// <summary>The options page values, read live by the systems.</summary>
        public static EducationSettings Settings { get; private set; }
        public static Game.Input.ProxyAction ToggleViewAction { get; private set; }

        private LocaleEN m_Locale;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info(nameof(OnLoad));

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                log.Info($"Current mod asset at {asset.path}");

            // Options page (Options > Education Planner Info View), saved between sessions.
            Settings = new EducationSettings(this);
            Settings.RegisterKeyBindings();
            Settings.RegisterInOptionsUI();
            AssetDatabase.global.LoadSettings(nameof(Education), Settings, new EducationSettings(this));

            // Optional key to open or close the view (none by default; set in the options).
            ToggleViewAction = Settings.GetAction(EducationSettings.kToggleViewAction);
            ToggleViewAction.shouldBeEnabled = true;

            // Text for the info view menu, legend, tooltips and options page.
            m_Locale = new LocaleEN(Settings);
            GameManager.instance.localizationManager.AddSource("en-US", m_Locale);

            // Register the "Education" info view and its modes.
            PrefabSystem prefabSystem = updateSystem.World.GetOrCreateSystemManaged<PrefabSystem>();
            EducationInfoview.Register(prefabSystem);

            // Colors are counted in the background before the game paints buildings, and copied
            // onto them right after, so ours are what gets rendered.
            updateSystem.UpdateBefore<EducationColorCacheSystem, ObjectColorSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<EducationColorSystem, ObjectColorSystem>(SystemUpdatePhase.Rendering);

            // City-wide numbers for the summary at the top of the view's panel (UI/Education.mjs).
            updateSystem.UpdateAt<EducationStatsSystem>(SystemUpdatePhase.UIUpdate);

            // Top-left button, keyboard shortcut and other UI options (UI/Education.mjs).
            updateSystem.UpdateAt<EducationUISystem>(SystemUpdatePhase.UIUpdate);

            // Lines between a selected school and its students' homes, drawn before the game renders its overlays.
            updateSystem.UpdateBefore<SchoolCommuteSystem, OverlayRenderSystem>(SystemUpdatePhase.Rendering);

            // Hover readout while the info view is open.
            updateSystem.UpdateAt<EducationTooltipSystem>(SystemUpdatePhase.UITooltip);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            if (m_Locale != null)
                GameManager.instance.localizationManager.RemoveSource("en-US", m_Locale);
            if (Settings != null)
            {
                Settings.UnregisterInOptionsUI();
                Settings = null;
            }
        }
    }
}
