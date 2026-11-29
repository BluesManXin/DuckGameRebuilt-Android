using System;
using System.IO;
using System.IO.Compression;
using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.Hardware.Input;
using Android.Net.Wifi;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using Sdl = SDL3.SDL;
using SysEnv = System.Environment;
using Org.Libsdl.App;

namespace DuckGame.Android
{
    [Activity(
        Label = "Duck Game Rebuilt",
        Icon = "@drawable/icon",
        HardwareAccelerated = true,
        ScreenOrientation = ScreenOrientation.Landscape,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.Keyboard |
                               ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode,
        Theme = "@android:style/Theme.NoTitleBar.Fullscreen")]
    public class MainActivity : SDLActivity
    {
        private const string Tag = "DuckGameAndroid";
        private const string ContentVersion = "1.4.8.5-a2";
        private static bool _started;
        private static string _joinAddress;
        private string _launchMode = "host";
        private bool _modsEnabled = true;
        private WifiManager.MulticastLock _multicastLock;
        private VirtualControlsOverlay _virtualControls;
        private InputManager _inputManager;
        private InputDeviceListener _inputDeviceListener;
        private bool _otgConnected;
        private bool _otgAutoHide = true;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            // Launch mode is chosen by LauncherActivity:
            //   host / offline / join (with duckgame_ip)
            string mode = Intent?.GetStringExtra("duckgame_mode");
            if (!string.IsNullOrEmpty(mode))
            {
                _launchMode = mode;
            }
            if (_launchMode == "join")
            {
                _joinAddress = Intent.GetStringExtra("duckgame_ip");
            }
            if (Intent != null && Intent.HasExtra("duckgame_mods"))
            {
                _modsEnabled = Intent.GetBooleanExtra("duckgame_mods", true);
            }
            _otgAutoHide = GetSharedPreferences("duckgame_launcher",
                    global::Android.Content.FileCreationMode.Private)
                .GetBoolean("otg_auto_hide", true);

            base.OnCreate(savedInstanceState);
            Window.AddFlags(global::Android.Views.WindowManagerFlags.KeepScreenOn);
            HideSystemUi();
            CreateVirtualControls();
            SetupInputDeviceWatcher();
        }

        protected override void OnResume()
        {
            base.OnResume();
            RefreshOtgState();
            try
            {
                var wifi = (WifiManager)GetSystemService(global::Android.Content.Context.WifiService);
                _multicastLock = wifi?.CreateMulticastLock("DuckGameLAN");
                if (_multicastLock != null)
                {
                    _multicastLock.SetReferenceCounted(false);
                    _multicastLock.Acquire();
                }
            }
            catch (System.Exception e)
            {
                Log.Warn(Tag, "Could not acquire multicast lock: " + e.Message);
            }
        }

        protected override void OnPause()
        {
            try
            {
                _multicastLock?.Release();
            }
            catch
            {
            }
            _multicastLock = null;
            _virtualControls?.SaveLayout();
            VirtualInput.ReleaseAll();
            base.OnPause();
        }

        protected override void OnDestroy()
        {
            if (_inputManager != null && _inputDeviceListener != null)
            {
                _inputManager.UnregisterInputDeviceListener(_inputDeviceListener);
            }
            base.OnDestroy();
        }

        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus)
            {
                HideSystemUi();
            }
        }

        private void HideSystemUi()
        {
            if (Window?.DecorView == null)
            {
                return;
            }
            Window.DecorView.SystemUiVisibility = (global::Android.Views.StatusBarVisibility)(
                global::Android.Views.SystemUiFlags.LayoutStable |
                global::Android.Views.SystemUiFlags.LayoutHideNavigation |
                global::Android.Views.SystemUiFlags.LayoutFullscreen |
                global::Android.Views.SystemUiFlags.HideNavigation |
                global::Android.Views.SystemUiFlags.Fullscreen |
                global::Android.Views.SystemUiFlags.ImmersiveSticky);
        }

        private void CreateVirtualControls()
        {
            _virtualControls = new VirtualControlsOverlay(this);
            AddContentView(_virtualControls, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent));
        }

        private void SetupInputDeviceWatcher()
        {
            try
            {
                _inputManager = (InputManager)GetSystemService(
                    global::Android.Content.Context.InputService);
                if (_inputManager != null)
                {
                    _inputDeviceListener = new InputDeviceListener(RefreshOtgState);
                    _inputManager.RegisterInputDeviceListener(
                        _inputDeviceListener, new Handler(Looper.MainLooper));
                }
            }
            catch (Exception e)
            {
                Log.Warn(Tag, "InputManager watcher failed: " + e.Message);
            }
            RefreshOtgState();
        }

        private sealed class InputDeviceListener : Java.Lang.Object, InputManager.IInputDeviceListener
        {
            private readonly Action _changed;

            public InputDeviceListener(Action changed)
            {
                _changed = changed;
            }

            public void OnInputDeviceAdded(int deviceId)
            {
                _changed();
            }

            public void OnInputDeviceChanged(int deviceId)
            {
                _changed();
            }

            public void OnInputDeviceRemoved(int deviceId)
            {
                _changed();
            }
        }

        private void RefreshOtgState()
        {
            if (_inputManager == null || _virtualControls == null)
            {
                return;
            }

            if (!_otgAutoHide)
            {
                _otgConnected = false;
                _virtualControls.Visibility = ViewStates.Visible;
                return;
            }

            bool external = false;
            int gamepads = 0;
            string names = string.Empty;
            try
            {
                foreach (int id in _inputManager.GetInputDeviceIds())
                {
                    global::Android.Views.InputDevice device = _inputManager.GetInputDevice(id);
                    if (device == null)
                    {
                        continue;
                    }

                    InputSourceType sources = device.Sources;
                    Log.Info(Tag, "Input " + id + ": name='" + device.Name +
                                  "' sources=" + sources + " external=" + device.IsExternal +
                                  " virtual=" + device.IsVirtual);

                    if (device.IsVirtual || IsBuiltInInputDevice(device.Name) ||
                        (sources & InputSourceType.Touchscreen) != 0)
                    {
                        continue;
                    }

                    bool isPad = (sources & (InputSourceType.Gamepad | InputSourceType.Joystick |
                                             InputSourceType.Dpad)) != 0;
                    bool isKeyboard = (sources & InputSourceType.Keyboard) != 0;
                    if (!isPad && !isKeyboard)
                    {
                        continue;
                    }

                    bool isExternal;
                    if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
                    {
                        isExternal = device.IsExternal;
                    }
                    else
                    {
                        isExternal = true;
                    }

                    if (isExternal)
                    {
                        external = true;
                        if (isPad)
                        {
                            gamepads++;
                        }
                        names += (names.Length == 0 ? string.Empty : ", ") + device.Name;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warn(Tag, "Could not enumerate input devices: " + e.Message);
            }

            if (external != _otgConnected)
            {
                _otgConnected = external;
                Log.Info(Tag, external
                    ? "OTG input connected, hiding virtual controls: " + names
                    : "OTG input disconnected, showing virtual controls");
                Toast.MakeText(this,
                    external
                        ? (gamepads > 0
                            ? "OTG 已连接（" + gamepads + " 个手柄），虚拟按键已隐藏"
                            : "OTG 已连接，虚拟按键已隐藏")
                        : "OTG 已断开，虚拟按键已恢复",
                    ToastLength.Short)?.Show();
            }

            _virtualControls.Visibility = external ? ViewStates.Gone : ViewStates.Visible;
        }

        private static bool IsBuiltInInputDevice(string name)
        {
            string lower = (name ?? string.Empty).ToLowerInvariant();
            return lower.Contains("gpio") ||
                   lower.Contains("keypad") ||
                   lower.Contains("power") ||
                   lower.Contains("volume") ||
                   lower.Contains("headset") ||
                   lower.Contains("jack") ||
                   lower.Contains("uinput") ||
                   lower.Contains("goodix") ||
                   lower.Contains("fpc") ||
                   lower.Contains("pmic") ||
                   lower.Contains("qcom") ||
                   lower.Contains("haptic") ||
                   lower.Contains("sensor") ||
                   lower.Contains("hall") ||
                   lower.Contains("stylus") ||
                   lower.Contains("touchpanel") ||
                   lower.Contains("touch panel") ||
                   lower.Contains("tp_") ||
                   lower.Contains("_tp") ||
                   lower.Contains("button") ||
                   lower.Contains("mtk") ||
                   lower.Contains("virtual");
        }

        public override void OnConfigurationChanged(Configuration newConfig)
        {
            base.OnConfigurationChanged(newConfig);
            RefreshOtgState();
        }

        protected override string[] GetLibraries()
        {
            // Order matters: SDL3 must be resident before FNA3D/FAudio.
            return new[] { "SDL3", "FAudio", "FNA3D" };
        }

        protected override void Main()
        {
            if (_started)
            {
                return;
            }
            _started = true;

            // SDLActivity calls Main() from a raw Java thread. Run the .NET
            // game on a thread created by the managed runtime so Mono has a
            // fully initialised thread state (otherwise assembly loading can
            // abort while resolving System.Private.CoreLib).
            var gameThread = new System.Threading.Thread(RunGame, 16 * 1024 * 1024)
            {
                Name = "DuckGameMain",
                IsBackground = false
            };
            gameThread.Start();
            gameThread.Join();
        }

        private void RunGame()
        {
            try
            {
                string root = FilesDir.AbsolutePath;
                AndroidRuntime.StorageRoot = root;
                AndroidRuntime.GameRoot = root;

                string externalRoot = PrepareExternalSaveRoot();
                AndroidRuntime.ExternalSaveRoot = externalRoot;
                string modsPath = externalRoot != null
                    ? Path.Combine(externalRoot, "Mods")
                    : Path.Combine(root, "DuckGame", "Mods");
                bool hasMods = false;
                try
                {
                    if (Directory.Exists(modsPath))
                    {
                        foreach (string entry in Directory.GetFileSystemEntries(modsPath))
                        {
                            if (Directory.Exists(entry))
                            {
                                hasMods = true;
                                break;
                            }
                        }
                    }
                }
                catch
                {
                }
                Log.Info(Tag, externalRoot != null
                    ? "User save folder: " + externalRoot
                    : "User save folder: private app storage");
                Log.Info(Tag, "Mods folder: " + modsPath + " (present=" + hasMods + ")");

                SysEnv.SetEnvironmentVariable("FNADROID", "1");
                SysEnv.SetEnvironmentVariable("FNA_PLATFORM_BACKEND", "SDL3");
                SysEnv.SetEnvironmentVariable("FNA3D_FORCE_DRIVER", "OpenGL");
                SysEnv.SetEnvironmentVariable("FNA_GRAPHICS_ENABLE_HIGHDPI", "0");
                SysEnv.SetEnvironmentVariable("FNA_GAMEPAD_NUM_GAMEPADS", "8");
                SysEnv.SetEnvironmentVariable("FNA_KEYBOARD_USE_SCANCODES", "1");
                SysEnv.CurrentDirectory = root;

                EnsureContent(root);
                Log.Info(Tag, "Starting Duck Game from " + root);

                var args = new System.Collections.Generic.List<string>
                {
                    "-nosteam",
                    "-nointro",
                    "-nofullscreen"
                };
                if (!_modsEnabled || !hasMods)
                {
                    args.Add("-nomods");
                }
                if (_launchMode == "join" && !string.IsNullOrEmpty(_joinAddress))
                {
                    AndroidRuntime.JoinAddress = _joinAddress;
                    args.Add("-startinlobby");
                    Log.Info(Tag, "Joining LAN host " + _joinAddress);
                }
                else if (_launchMode == "offline")
                {
                    args.Add("-startinlobby");
                    Log.Info(Tag, "Starting offline lobby");
                }
                else
                {
                    args.Add("-testserver2");
                    Log.Info(Tag, "Hosting LAN lobby");
                }

                Program.Main(args.ToArray());
            }
            catch (Exception e)
            {
                Log.Error(Tag, "Fatal startup error: " + e);
                throw;
            }
        }

        /// <summary>
        /// Content is shipped as one compressed asset and unpacked once into
        /// the app's private directory, because FNA reads it through normal
        /// File/Directory APIs rather than Android's AssetManager.
        /// </summary>
        private string PrepareExternalSaveRoot()
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
                {
                    if (!global::Android.OS.Environment.IsExternalStorageManager)
                    {
                        return null;
                    }
                }
                else if (CheckSelfPermission(
                             global::Android.Manifest.Permission.WriteExternalStorage) !=
                         global::Android.Content.PM.Permission.Granted)
                {
                    return null;
                }

                string root = Path.Combine(
                    global::Android.OS.Environment.ExternalStorageDirectory.AbsolutePath,
                    "DuckGameRebuilt");
                Directory.CreateDirectory(root);
                Directory.CreateDirectory(Path.Combine(root, "Levels"));
                Directory.CreateDirectory(Path.Combine(root, "Mods"));

                string readme = Path.Combine(root, "README.txt");
                if (!File.Exists(readme))
                {
                    File.WriteAllText(readme,
                        "Duck Game Rebuilt\r\n" +
                        "=================\r\n\r\n" +
                        "Levels/ : put .lev map files here\r\n" +
                        "Mods/   : put Duck Game mod folders here\r\n\r\n" +
                        "Both folders are read when the game launches.\r\n");
                }
                return root;
            }
            catch (Exception e)
            {
                Log.Warn(Tag, "External save folder unavailable: " + e.Message);
                return null;
            }
        }

        private void EnsureContent(string root)
        {
            string marker = Path.Combine(root, ".content-version");
            string contentDir = Path.Combine(root, "Content");
            if (File.Exists(marker) && Directory.Exists(contentDir) &&
                File.ReadAllText(marker).Trim() == ContentVersion)
            {
                return;
            }

            Log.Info(Tag, "Unpacking game content (first launch)...");
            using (Stream packed = Assets.Open("content.zip"))
            using (var archive = new ZipArchive(packed, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        continue;
                    }

                    // Some zip writers (including .NET on Windows) store
                    // backslashes even though the format requires slashes.
                    string entryName = entry.FullName.Replace('\\', '/');
                    string destination = Path.GetFullPath(Path.Combine(root, entryName));
                    if (!destination.StartsWith(Path.GetFullPath(root), StringComparison.Ordinal))
                    {
                        continue; // defensive: no zip-slip
                    }

                    string directory = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    using (Stream input = entry.Open())
                    using (FileStream output = File.Create(destination))
                    {
                        input.CopyTo(output, 1024 * 128);
                    }
                }
            }

            File.WriteAllText(marker, ContentVersion);
            Log.Info(Tag, "Game content unpacked.");
        }
    }
}
