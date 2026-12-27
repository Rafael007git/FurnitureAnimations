using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using FurnitureAnimations;
using HarmonyLib;

namespace FurnitureAnimationsMod
{
    // Проверь, чтобы имя исполняемого файла игры было написано без ошибок
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency("aedenthorn.PoseAnimations", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInProcess("She Will Punish Them.exe")]
    public class Plugin : BaseUnityPlugin // <-- КРИТИЧНО: Класс ОБЯЗАТЕЛЬНО должен быть public и наследоваться от BaseUnityPlugin
    {
        public const string PluginGuid = "com.lorifel007.furnitureanimations";
        public const string PluginName = "Furniture Animations Mod";
        public const string PluginVersion = "1.14.1";

        public static ManualLogSource Log;
        private Harmony harmony;
        public static bool IsAnyPoseSelected = false;

        public static ConfigEntry<bool> EnableDebugRadar;
        public static ConfigEntry<bool> ForceAbsoluteSkeletalReset;
        public static ConfigEntry<float> SlotsPanelOffsetX;
        public static ConfigEntry<float> SlotsPanelOffsetY;

        // BepInEx ищет именно метод Awake без параметров
        private void Awake()
        {
            Log = Logger;
            Log.LogInfo("[FurnitureMod] Initializing plugin...");

            EditorUiManager.Initialize();

            try
            {
                // Запускаем наш менеджер конфигураций
                ConfigManager.Initialize();

                // Применяем Harmony патчи
                harmony = new Harmony(PluginGuid);
                foreach (var type in System.Reflection.Assembly.GetExecutingAssembly().GetTypes())
                {
                    try
                    {
                        harmony.CreateClassProcessor(type).Patch();
                    }
                    catch (System.Exception ex)
                    {
                        Log.LogWarning($"[Harmony] Skipped patch {type.Name}: {ex.Message}");
                    }
                }

                Log.LogInfo("[FurnitureMod] Plugin successfully loaded and applied patches!");

            }
            catch (System.Exception ex)
            {
                Log.LogError($"[FurnitureMod] Сбой при загрузке плагина: {ex.Message}");
            }

            EnableDebugRadar = Config.Bind(
                "Debug Settings",                             // Вкладка та же
                "Enable Debug Radar",                         // Имя параметра
                false,                                        // По умолчанию false (спрятан)
                "Show the green onscreen diagnostic radar window with frame timing and pivot matrix telemetry."
            );

            ForceAbsoluteSkeletalReset = Config.Bind(
                "Debug Settings",                             // Имя вкладки/секции
                "Force Absolute Skeletal Reset",               // Имя параметра
                true,                                         // По умолчанию true
                "True: Forces all unused bones to reset to zero (prevents pose dependency). False: Enables original additive behavior from Aedenthorn."
            );

            SlotsPanelOffsetX = Config.Bind("MultiSeatUI", "SlotsPanelOffsetX", 375f, "Horizontal offset from screen center for companion portrait slots in UIPose");
            SlotsPanelOffsetY = Config.Bind("MultiSeatUI", "SlotsPanelOffsetY", -75f, "Vertical offset from screen center for companion portrait slots in UIPose");

            this.gameObject.AddComponent<LoveSensorGeometry>();
            this.gameObject.AddComponent<LateKinematicRunner>();

            if (EnableDebugRadar.Value)
            {
                this.gameObject.AddComponent<PelvisConflictTracer>();
            }

        }

        private void OnDestroy()
        {
            harmony?.UnpatchSelf();
        }
    }

}
