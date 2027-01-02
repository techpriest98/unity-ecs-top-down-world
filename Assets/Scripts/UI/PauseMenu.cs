using System;
using Game.Scenes;
using Game.World.Generation;
using Game.World.Saving;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Game.UI
{
    [DefaultExecutionOrder(-10000)]
    public sealed class PauseMenu : MonoBehaviour
    {
        [SerializeField]
        private GameObject pausePanel;
        [SerializeField]
        private CanvasGroup formGroup;
        [SerializeField]
        private TMP_Text errorText;
        [SerializeField] 
        private string mainMenuSceneName = "MainMenu";

        private bool isLeaving;
        private EquipmentHud progressionHud;
        private SettingsMenu settingsMenu;

        private SimulationSystemGroup simulationGroup;
        private Unity.Entities.World pausedWorld;
        private bool simulationWasEnabled;
        public bool IsPaused { get; private set; }

        private void Awake()
        {
            settingsMenu = GetComponent<SettingsMenu>();
            if (pausePanel != null)
                pausePanel.SetActive(false);
        }

        private void Update()
        {
            if (isLeaving)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (progressionHud != null)
            {
                if (keyboard.oKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame) Resume();
                return;
            }
            if (keyboard.oKey.wasPressedThisFrame && !IsPaused && !EquipmentHud.IsBlockPickerOpen)
            {
                var hud = FindFirstObjectByType<EquipmentHud>();
                if (hud != null)
                {
                    Pause();
                    if (IsPaused)
                    {
                        progressionHud = hud;
                        pausePanel.SetActive(false);
                        hud.ShowProgression(true);
                    }
                }
                return;
            }
            if (!keyboard.escapeKey.wasPressedThisFrame) return;
            if (EquipmentHud.IsBlockPickerOpen)
            {
                EquipmentHud.CancelBlockPicker();
                return;
            }

            if (IsPaused && settingsMenu != null && settingsMenu.TryBack())
                return;
            if (IsPaused)
                Resume();
            else
                Pause();
        }

        public void Pause()
        {
            if (isLeaving || IsPaused || pausePanel == null)
                return;

            Unity.Entities.World world = GameSessionWorld.ActiveWorld;
            if (world == null || !world.IsCreated) return;

            SimulationSystemGroup group = world.GetExistingSystemManaged<SimulationSystemGroup>();
            if (group == null) return;

            pausedWorld = world;
            simulationGroup = group;
            simulationWasEnabled = group.Enabled;
            group.Enabled = false;
            IsPaused = true;
            if (errorText != null) errorText.text = world.GetExistingSystemManaged<WorldStateSystem>()?.LoadError ?? string.Empty;
            pausePanel.SetActive(true);
        }

        public void Resume()
        {
            if (isLeaving || !IsPaused) return;
            if (settingsMenu != null) settingsMenu.Close();
            if (pausedWorld != null && pausedWorld.IsCreated && simulationGroup != null)
                simulationGroup.Enabled = simulationWasEnabled;

            if (progressionHud != null) progressionHud.ShowProgression(false);
            progressionHud = null;
            IsPaused = false;
            simulationGroup = null;
            pausedWorld = null;
            if (pausePanel != null) pausePanel.SetActive(false);
        }

        public void ReturnToMainMenu()
        {
            if (isLeaving || !IsPaused) return;
            if (formGroup == null || errorText == null)
            {
                Debug.LogError("Assign Form Group and Error Text.", this);
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
            {
                errorText.text = "Main menu scene is missing from the build scene list.";
                return;
            }

            bool wasInteractable = formGroup.interactable;
            isLeaving = true;
            formGroup.interactable = false;
            errorText.text = "Loading main menu...";
            Unity.Entities.World worldToDispose = pausedWorld;
            try
            {
                WorldStateSystem stateSystem = worldToDispose.GetExistingSystemManaged<WorldStateSystem>();

                if (stateSystem == null)
                    throw new InvalidOperationException("WorldStateSystem is missing.");

                if (!stateSystem.TrySave(out string saveError))
                {
                    isLeaving = false;
                    formGroup.interactable = wasInteractable;
                    errorText.text = saveError;
                    return;
                }

                AsyncOperation operation = GameSessionWorld.LoadMainMenu(mainMenuSceneName);

                if (operation == null)
                    throw new InvalidOperationException("Scene loading did not start.");

            }
            catch (Exception exception)
            {
                isLeaving = false;
                formGroup.interactable = wasInteractable;
                errorText.text = "Could not open the main menu. Please try again.";
                Debug.LogException(exception, this);
            }
        }

        private void OnDisable() => Resume();
    }
}
