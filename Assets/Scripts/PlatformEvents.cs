using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace Protobot
{
    public class PlatformEvents : MonoBehaviour
    {
        private const float MacMemoryCleanupIntervalSeconds = 120f;
        private const long MacManagedMemoryGrowthThresholdBytes = 64L * 1024L * 1024L;

        public UnityEvent OnWebStart;
        public UnityEvent OnWindowsStart;
        public UnityEvent OnMacStart;
        public UnityEvent OnLinuxStart;

        private Coroutine macMemoryCleanupRoutine;
        private bool isMemoryCleanupRunning;
        private long lastManagedMemoryBytes;

        private void OnEnable()
        {
            Application.lowMemory += HandleLowMemory;
        }

        private void OnDisable()
        {
            Application.lowMemory -= HandleLowMemory;

            if (macMemoryCleanupRoutine != null)
            {
                StopCoroutine(macMemoryCleanupRoutine);
                macMemoryCleanupRoutine = null;
            }
        }

        private void Awake()
        {
            if (AppPlatform.OnWindows)
            {
                Application.targetFrameRate = 60;
                OnWindowsStart?.Invoke();
            }
            else if (AppPlatform.OnWeb)
            {
                OnWebStart?.Invoke();
            }
            else if (AppPlatform.OnMac)
            {
                Application.targetFrameRate = 60;
                ConfigureMacMemoryMaintenance();
                OnMacStart?.Invoke();
            }
            else if (AppPlatform.OnLinux)
            {
                Application.targetFrameRate = 60;
                OnLinuxStart?.Invoke();
            }
        }

        private Vector2Int windowedSize;
        private UnityEngine.UI.Toggle fullscreenToggle;
        private float ignoreToggleSyncUntil;

        private void Start()
        {
            var toggleObj = GameObject.Find("Fullscreen Toggle");
            if (toggleObj != null)
                fullscreenToggle = toggleObj.GetComponent<UnityEngine.UI.Toggle>();
        }

        private void Update()
        {
            // F11 toggles fullscreen (#56)
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f11Key.wasPressedThisFrame && !InputEvents.InputEvent.IsTypingInTextField())
                SetFullscreen(!Screen.fullScreen);

            // Keep the top bar toggle in sync when fullscreen changes some other way (F11, Alt+Enter, OS)
            if (fullscreenToggle != null && Time.unscaledTime > ignoreToggleSyncUntil && fullscreenToggle.isOn != Screen.fullScreen)
                fullscreenToggle.SetIsOnWithoutNotify(Screen.fullScreen);
        }

        /// <summary>
        /// Switches between a borderless fullscreen window at the desktop resolution and the previous window size.
        /// Previously this switched to exclusive fullscreen at the current window size (e.g. 1280x720), which
        /// changed the monitor's resolution or did nothing useful (#56).
        /// </summary>
        public void SetFullscreen(bool value)
        {
            if (AppPlatform.OnWeb)
            {
                Screen.fullScreen = value;
                return;
            }

            if (value == Screen.fullScreen) return;

            // Screen.fullScreen only updates after the mode change is applied, don't fight the toggle meanwhile
            ignoreToggleSyncUntil = Time.unscaledTime + 0.5f;

            if (value)
            {
                windowedSize = new Vector2Int(Screen.width, Screen.height);
                Resolution desktop = Screen.currentResolution;
                Screen.SetResolution(desktop.width, desktop.height, FullScreenMode.FullScreenWindow);
            }
            else
            {
                Resolution desktop = Screen.currentResolution;
                int width = windowedSize.x > 0 ? windowedSize.x : desktop.width * 3 / 4;
                int height = windowedSize.y > 0 ? windowedSize.y : desktop.height * 3 / 4;

                // coming back from a fullscreen start the stored size can be the whole screen
                if (width >= desktop.width || height >= desktop.height)
                {
                    width = desktop.width * 3 / 4;
                    height = desktop.height * 3 / 4;
                }

                Screen.SetResolution(width, height, FullScreenMode.Windowed);
            }
        }

        private void ConfigureMacMemoryMaintenance()
        {
            // Keep quality unchanged; only reduce memory pressure from unused assets/managed allocations.
            lastManagedMemoryBytes = GC.GetTotalMemory(false);

            if (macMemoryCleanupRoutine == null)
            {
                macMemoryCleanupRoutine = StartCoroutine(MacMemoryCleanupLoop());
            }
        }

        private IEnumerator MacMemoryCleanupLoop()
        {
            while (AppPlatform.OnMac)
            {
                yield return new WaitForSecondsRealtime(MacMemoryCleanupIntervalSeconds);

                var currentManagedMemory = GC.GetTotalMemory(false);
                var managedGrowth = currentManagedMemory - lastManagedMemoryBytes;

                if (managedGrowth >= MacManagedMemoryGrowthThresholdBytes)
                {
                    yield return CleanupMemory(forceFullGc: false);
                }

                lastManagedMemoryBytes = GC.GetTotalMemory(false);
            }
        }

        private void HandleLowMemory()
        {
            if (!AppPlatform.OnMac || isMemoryCleanupRunning)
            {
                return;
            }

            StartCoroutine(CleanupMemory(forceFullGc: true));
        }

        private IEnumerator CleanupMemory(bool forceFullGc)
        {
            isMemoryCleanupRunning = true;

            yield return Resources.UnloadUnusedAssets();

            if (forceFullGc)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            isMemoryCleanupRunning = false;
        }
    }
}
