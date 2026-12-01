using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using UnityEngine;
using UnityEngine.Audio;

namespace AutoPlayMod
{
    [BepInPlugin("com.cownow.autoplay", "AutoPlay", "1.2.0")]
    public class AutoPlay : BaseUnityPlugin
    {
        public static AutoPlay Instance { get; private set; }
        public ConfigEntry<KeyCode> configToggleKey;
        public ConfigEntry<bool> configPlaySoundFeedback;
        public ConfigEntry<bool> configModEnabled;
        public ConfigEntry<bool> configAllPerfect;


        private void Awake()
        {
            var harmony = new Harmony("com.cownow.autoplay");

            Instance = this;
            configToggleKey = Config.Bind("General", "ToggleKey", KeyCode.F8, "Autoplay Toggle Key");
            configPlaySoundFeedback = Config.Bind("General", "PlaySoundFeedback", true, "Play sound feedback when autoplay is toggled");
            configModEnabled = Config.Bind("General", "ModEnabled", true, "Enable or disable the AutoPlay mod");
            configAllPerfect = Config.Bind("Mod Settings", "NoMargin", false, "Remove hit margins");

            harmony.PatchAll();

            Logger.LogInfo("========================================");
            Logger.LogInfo("Auto Play Mod v1.2.1");
            Logger.LogInfo("Auto play songs but normally score");
            Logger.LogInfo("                --by CowNow");
            Logger.LogInfo("========================================");
        }
    }

    public class AutoPlayMod
    {
        // Mod Configuration
        private static KeyCode toggleKey = AutoPlay.Instance.configToggleKey.Value;
        private static bool modEnabled = AutoPlay.Instance.configModEnabled.Value;
        private static bool playSoundFeedback = AutoPlay.Instance.configPlaySoundFeedback.Value;
        private static bool allPerfect = AutoPlay.Instance.configAllPerfect.Value;

        private static string customAutoPlayText = "AutoPlay (Mod)";

        // Autoplay Status
        private static bool customAutoPlayEnabled = false;
        private static GUIStyle notificationStyle;
        private static string notificationText = "";
        private static float notificationTime = 0f;
        private static float notificationDuration = 2f;

        [HarmonyPatch(typeof(scrUIController), "Update")]
        public class UIController_Update
        {
            public static void Postfix()
            {
                if (!modEnabled) return;

                if (Input.GetKeyDown(toggleKey))
                {
                    ToggleAutoPlay();
                }
            }

            private static void ToggleAutoPlay()
            {
                customAutoPlayEnabled = !customAutoPlayEnabled;
                Debug.Log($"[AutoPlayToggleMod] AutoPlay Status: {customAutoPlayEnabled}");
                PlayToggleFeedback();
            }

            private static void PlayToggleFeedback()
            {
                if (!playSoundFeedback) return;

                try
                {
                    string soundName = customAutoPlayEnabled ? "sndPowerUp" : "sndPowerDown";
                    AudioMixerGroup mixerGroup = RDUtils.GetMixerGroup("ConductorPlaySound");
                    AudioManager.Play(soundName, AudioSettings.dspTime, mixerGroup, 1.5f);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[AutoPlayMod] Failed to play sound: {e.Message}");
                }
            }
        }

        [HarmonyPatch(typeof(scrMarginTracker), "AddHit")]
        public class MarginTracker_AddHit
        {
            public static bool Prefix(ref HitMargin hit)
            {
                if (!modEnabled || !customAutoPlayEnabled) return true;

                if (hit == HitMargin.Auto) hit = HitMargin.XPerfect;

                return true;
            }
        }

        [HarmonyPatch(typeof(scrPlanet), "SwitchChosen")]
        public class Planet_SwitchChosen_SetAutoFlags
        {
            public static void Prefix(scrPlanet __instance)
            {
                if (!modEnabled || !customAutoPlayEnabled) return;

                if (!allPerfect) return;

                scrFloor currentFloor = __instance.currfloor;

                if (currentFloor != null)
                {
                    currentFloor.auto = true;

                    if (currentFloor.nextfloor != null)
                    {
                        currentFloor.nextfloor.auto = true;
                    }
                }
            }

            public static void Postfix(scrPlanet __instance)
            {
                if (!modEnabled || !customAutoPlayEnabled) return;

                scrFloor currentFloor = __instance.currfloor;

                if (currentFloor != null)
                {
                    currentFloor.auto = false;

                    if (currentFloor.nextfloor != null)
                    {
                        currentFloor.nextfloor.auto = false;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(scrPlayer), "Update")]
        public class Player_Update
        {
            public static void Postfix(scrPlayer __instance)
            {
                if (!modEnabled || !customAutoPlayEnabled) return;

                try
                {
                    scrController controller = scrController.instance;
                    if (controller == null || controller.state != States.PlayerControl)
                    {
                        return;
                    }

                    scrPlanet chosenPlanet = __instance.planetarySystem?.chosenPlanet;

                    if (chosenPlanet != null && chosenPlanet.AutoShouldHitNow())
                    {
                        __instance.Hit(null, isAuto: false);
                        Debug.Log("[AutoPlayMod] Hit!");
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[AutoPlayMod] Failed to hit: {e}");
                }
            }
        }
        [HarmonyPatch(typeof(scrShowIfDebug), "Update")]
        public class ShowIfDebug_Update
        {
            public static void Postfix(scrShowIfDebug __instance)
            {
                if (!modEnabled) return;

                var txtField = typeof(scrShowIfDebug).GetField("txt",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                if (txtField != null)
                {
                    var txt = txtField.GetValue(__instance) as UnityEngine.UI.Text;
                    if (txt != null && txt.enabled)
                    {
                        if (txt.text.Contains("AutoPlay") || txt.text.Contains("autoplay") || txt.text == RDString.Get("status.autoplay"))
                        {
                            txt.text = customAutoPlayText;
                        }
                    }
                }
            }
        }

        [HarmonyPatch(typeof(scrPlanet), "AutoShouldHitNow")]
        public class HitCheck
        {
            private static readonly System.Random _rng = new System.Random();
            public static float GetRandomOffset()
            {
                lock (_rng)
                {
                    // NextDouble → [0,1)
                    return (float)(0.5 + _rng.NextDouble() * 6.5);
                }
            }

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var codes = new List<CodeInstruction>(instructions);
                bool found = false;
                var randMethod = AccessTools.Method(typeof(HitCheck), nameof(GetRandomOffset));

                for (int i = 0; i < codes.Count; i++)
                {
                    var ci = codes[i];
                    if (!found && ci.LoadsConstant(0.5f))
                    {
                        found = true;
                        // found at GetAdjustedAngleBoundaryInDeg()
                        //
                        // XPerfect = Math.Max(12.5, scrMisc.TimeToAngleInRad(0.01666666753590107, bpmTimesSpeed, 1.0, false) * 57.295780181884766);
                        ci.opcode = OpCodes.Call;
                        ci.operand = randMethod;
                        break;
                    }
                }

                if (!found)
                {
                    Debug.LogError("[AutoPlayMod] Failed to patch tick.");
                }
                return codes;
            }


        }
    }
}
