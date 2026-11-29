using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Net.Wifi;
using Android.OS;
using Android.Provider;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Path = System.IO.Path;

namespace DuckGame.Android
{
    [Activity(
        Label = "Duck Game Rebuilt",
        MainLauncher = true,
        Exported = true,
        Icon = "@drawable/icon",
        HardwareAccelerated = true,
        ScreenOrientation = ScreenOrientation.Landscape,
        Theme = "@android:style/Theme.NoTitleBar.Fullscreen")]
    public class LauncherActivity : Activity
    {
        private const string Prefs = "duckgame_launcher";
        private EditText _ipInput;
        private TextView _hostIp;
        private TextView _storageStatus;
        private TextView _modsToggle;
        private TextView _modsList;
        private TextView _otgToggle;
        private bool _modsEnabled = true;
        private bool _otgAutoHide = true;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            Window.AddFlags(WindowManagerFlags.KeepScreenOn);
            HideSystemUi();
            BuildUi();
            UpdateChecker.Check(this);
        }

        protected override void OnResume()
        {
            base.OnResume();
            HideSystemUi();
            UpdateHostIp();
            UpdateStorageStatus();
            UpdateModsStatus();
            UpdateOtgStatus();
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
            Window.DecorView.SystemUiVisibility = (StatusBarVisibility)(
                SystemUiFlags.LayoutStable |
                SystemUiFlags.LayoutHideNavigation |
                SystemUiFlags.LayoutFullscreen |
                SystemUiFlags.HideNavigation |
                SystemUiFlags.Fullscreen |
                SystemUiFlags.ImmersiveSticky);
        }

        private int Dp(float value)
        {
            return (int)(value * Resources.DisplayMetrics.Density);
        }

        private void BuildUi()
        {
            var root = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical
            };
            root.SetGravity(GravityFlags.Center);
            root.SetBackgroundColor(global::Android.Graphics.Color.ParseColor("#0D131A"));
            root.SetPadding(Dp(24), Dp(8), Dp(24), Dp(8));

            var title = new TextView(this)
            {
                Text = "DUCK GAME REBUILT",
                TextSize = 30f,
                Gravity = GravityFlags.Center
            };
            title.SetTextColor(global::Android.Graphics.Color.ParseColor("#F4E7C3"));
            title.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
            root.AddView(title, MatchWrap());

            var subtitle = new TextView(this)
            {
                Text = "ANDROID  /  TOUCH / OTG / LAN",
                TextSize = 12f,
                Gravity = GravityFlags.Center
            };
            subtitle.SetTextColor(global::Android.Graphics.Color.ParseColor("#7FB7B0"));
            root.AddView(subtitle, MarginWrap(0, 2, 0, 10));

            root.AddView(MakeButton("HOST LAN", "#1E7A72", () => StartGame("host", null)),
                ButtonParams());

            _hostIp = new TextView(this)
            {
                Text = "HOST IP",
                TextSize = 11f,
                Gravity = GravityFlags.Center
            };
            _hostIp.SetTextColor(global::Android.Graphics.Color.ParseColor("#6E7D8A"));
            root.AddView(_hostIp, MarginWrap(0, 4, 0, 0));
            UpdateHostIp();

            _storageStatus = new TextView(this)
            {
                Text = "STORAGE",
                TextSize = 10f,
                Gravity = GravityFlags.Center
            };
            _storageStatus.SetTextColor(global::Android.Graphics.Color.ParseColor("#6E7D8A"));
            _storageStatus.Click += (sender, e) => RequestStorageAccess();
            root.AddView(_storageStatus, MarginWrap(0, 2, 0, 0));
            UpdateStorageStatus();

            _modsEnabled = GetSharedPreferences(Prefs, FileCreationMode.Private)
                .GetBoolean("mods_enabled", true);
            var modsRow = new LinearLayout(this)
            {
                Orientation = Orientation.Horizontal
            };
            modsRow.SetGravity(GravityFlags.Center);
            _modsToggle = new TextView(this)
            {
                Text = "MODS: ON",
                TextSize = 10f
            };
            _modsToggle.SetTextColor(global::Android.Graphics.Color.ParseColor("#5E9E97"));
            _modsToggle.Click += (sender, e) => ToggleMods();
            modsRow.AddView(_modsToggle);

            _modsList = new TextView(this)
            {
                Text = "   VIEW MOD LIST",
                TextSize = 10f
            };
            _modsList.SetTextColor(global::Android.Graphics.Color.ParseColor("#8FA6B5"));
            _modsList.Click += (sender, e) => ShowModList();
            modsRow.AddView(_modsList);

            _otgAutoHide = GetSharedPreferences(Prefs, FileCreationMode.Private)
                .GetBoolean("otg_auto_hide", true);
            _otgToggle = new TextView(this)
            {
                Text = "   OTG AUTO: ON",
                TextSize = 10f
            };
            _otgToggle.SetTextColor(global::Android.Graphics.Color.ParseColor("#8FA6B5"));
            _otgToggle.Click += (sender, e) => ToggleOtgAuto();
            modsRow.AddView(_otgToggle);
            root.AddView(modsRow, MarginWrap(0, 0, 0, 0));
            UpdateModsStatus();
            UpdateOtgStatus();

            var joinLabel = new TextView(this)
            {
                Text = "JOIN ADDRESS  (IP:PORT)",
                TextSize = 12f,
                Gravity = GravityFlags.Center
            };
            joinLabel.SetTextColor(global::Android.Graphics.Color.ParseColor("#9CA9B5"));
            root.AddView(joinLabel, MarginWrap(0, 8, 0, 2));

            _ipInput = new EditText(this)
            {
                Hint = "192.168.1.100:1337",
                InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions,
                TextSize = 16f
            };
            _ipInput.SetTextColor(global::Android.Graphics.Color.White);
            _ipInput.SetSingleLine(true);
            _ipInput.SetHintTextColor(global::Android.Graphics.Color.ParseColor("#607080"));
            _ipInput.SetPadding(Dp(14), Dp(10), Dp(14), Dp(10));
            _ipInput.Background = RoundRect("#222D38", "#3A4A5A", 10);

            var prefs = GetSharedPreferences(Prefs, FileCreationMode.Private);
            _ipInput.Text = prefs.GetString("last_ip", string.Empty);
            root.AddView(_ipInput, FieldParams());

            root.AddView(MakeButton("JOIN IP", "#B96A2C", JoinPressed),
                ButtonParams());

            root.AddView(MakeButton("OFFLINE / LOCAL", "#2C3947", () => StartGame("offline", null)),
                ButtonParams());

            var hint = new TextView(this)
            {
                Text = "Touch sticks - OTG auto-hide - Local / LAN",
                TextSize = 12f,
                Gravity = GravityFlags.Center
            };
            hint.SetTextColor(global::Android.Graphics.Color.ParseColor("#6E7D8A"));
            root.AddView(hint, MarginWrap(0, 10, 0, 0));

            var checkUpdate = new TextView(this)
            {
                Text = "CHECK FOR UPDATES",
                TextSize = 10f,
                Gravity = GravityFlags.Center
            };
            checkUpdate.SetTextColor(global::Android.Graphics.Color.ParseColor("#5E9E97"));
            checkUpdate.Click += (sender, e) => UpdateChecker.Check(this, true);
            root.AddView(checkUpdate, MarginWrap(0, 2, 0, 0));

            SetContentView(root);
        }

        private static LinearLayout.LayoutParams MatchWrap()
        {
            return new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent);
        }

        private static LinearLayout.LayoutParams MarginWrap(int left, int top, int right, int bottom)
        {
            var parameters = MatchWrap();
            parameters.SetMargins(left, top, right, bottom);
            return parameters;
        }

        private LinearLayout.LayoutParams ButtonParams()
        {
            var parameters = new LinearLayout.LayoutParams(Dp(380), Dp(46));
            parameters.SetMargins(0, Dp(6), 0, 0);
            return parameters;
        }

        private LinearLayout.LayoutParams FieldParams()
        {
            return new LinearLayout.LayoutParams(Dp(380), Dp(44));
        }

        private Button MakeButton(string text, string color, Action action)
        {
            var button = new Button(this)
            {
                Text = text,
                TextSize = 18f,
            };
            button.SetTextColor(global::Android.Graphics.Color.White);
            button.Background = RoundRect(color, "#8FA6B5", 10);
            button.Click += (sender, e) => action();
            return button;
        }

        private Drawable RoundRect(string fill, string stroke, float radiusDp)
        {
            var drawable = new GradientDrawable();
            drawable.SetColor(global::Android.Graphics.Color.ParseColor(fill));
            drawable.SetStroke(Dp(1), global::Android.Graphics.Color.ParseColor(stroke));
            drawable.SetCornerRadius(Dp(radiusDp));
            return drawable;
        }

        private string ExternalRoot =>
            Path.Combine(global::Android.OS.Environment.ExternalStorageDirectory.AbsolutePath,
                "DuckGameRebuilt");

        private bool HasStorageAccess()
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
            {
                return global::Android.OS.Environment.IsExternalStorageManager;
            }
            return CheckSelfPermission(global::Android.Manifest.Permission.WriteExternalStorage) ==
                   Permission.Granted;
        }

        private void RequestStorageAccess()
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
                {
                    StartActivity(new Intent(
                        Settings.ActionManageAppAllFilesAccessPermission,
                        global::Android.Net.Uri.Parse("package:" + PackageName)));
                }
                else
                {
                    RequestPermissions(
                        new[] { global::Android.Manifest.Permission.WriteExternalStorage }, 1001);
                }
            }
            catch (Exception e)
            {
                Toast.MakeText(this, "打开存储权限设置失败: " + e.Message,
                    ToastLength.Long)?.Show();
            }
        }

        private void ToggleMods()
        {
            _modsEnabled = !_modsEnabled;
            GetSharedPreferences(Prefs, FileCreationMode.Private)
                .Edit().PutBoolean("mods_enabled", _modsEnabled).Apply();
            UpdateModsStatus();
        }

        private void ToggleOtgAuto()
        {
            _otgAutoHide = !_otgAutoHide;
            GetSharedPreferences(Prefs, FileCreationMode.Private)
                .Edit().PutBoolean("otg_auto_hide", _otgAutoHide).Apply();
            UpdateOtgStatus();
        }

        private void UpdateOtgStatus()
        {
            if (_otgToggle == null)
            {
                return;
            }
            _otgToggle.Text = _otgAutoHide ? "   OTG AUTO: ON" : "   OTG AUTO: OFF";
            _otgToggle.SetTextColor(global::Android.Graphics.Color.ParseColor(
                _otgAutoHide ? "#8FA6B5" : "#D08A4A"));
        }

        private string SaveRoot =>
            HasStorageAccess()
                ? ExternalRoot
                : Path.Combine(FilesDir.AbsolutePath, "DuckGame");

        private string ModsRoot => Path.Combine(SaveRoot, "Mods");

        private void UpdateModsStatus()
        {
            if (_modsToggle == null)
            {
                return;
            }
            if (!_modsEnabled)
            {
                _modsToggle.Text = "MODS: OFF";
                _modsToggle.SetTextColor(global::Android.Graphics.Color.ParseColor("#D08A4A"));
                return;
            }
            int loaded = 0;
            try
            {
                foreach (ModStatusEntry entry in ReadModStatus().Values)
                {
                    if (entry.State == "LOADED")
                    {
                        loaded++;
                    }
                }
            }
            catch
            {
            }
            _modsToggle.Text = loaded > 0 ? "MODS: ON (" + loaded + ")" : "MODS: ON";
            _modsToggle.SetTextColor(global::Android.Graphics.Color.ParseColor("#5E9E97"));
        }

        private sealed class ModStatusEntry
        {
            public string State;
            public string Folder;
            public string Name;
            public string Error;
        }

        private Dictionary<string, ModStatusEntry> ReadModStatus()
        {
            var result = new Dictionary<string, ModStatusEntry>();
            string path = Path.Combine(SaveRoot, "mod_status.txt");
            if (!File.Exists(path))
            {
                return result;
            }
            foreach (string line in File.ReadAllLines(path))
            {
                string[] parts = line.Split('\t');
                if (parts.Length < 3 || parts[0] == "NOMODS")
                {
                    continue;
                }
                var entry = new ModStatusEntry
                {
                    State = parts[0],
                    Folder = parts[1],
                    Name = parts[2],
                    Error = parts.Length > 4 ? parts[4] : string.Empty
                };
                string key = !string.IsNullOrEmpty(entry.Folder) ? entry.Folder : entry.Name;
                if (!string.IsNullOrEmpty(key))
                {
                    result[key] = entry;
                }
            }
            return result;
        }

        private void ShowModList()
        {
            var text = new StringBuilder();
            Dictionary<string, ModStatusEntry> status;
            try
            {
                status = ReadModStatus();
            }
            catch (Exception e)
            {
                text.AppendLine("Could not read mod status: " + e.Message);
                status = new Dictionary<string, ModStatusEntry>();
            }

            int loaded = 0;
            int errors = 0;
            int disabled = 0;
            int unknown = 0;
            try
            {
                if (!Directory.Exists(ModsRoot))
                {
                    text.AppendLine("Mods folder not found:");
                    text.AppendLine(ModsRoot);
                }
                else
                {
                    var folders = new List<string>(Directory.GetDirectories(ModsRoot));
                    folders.Sort(StringComparer.OrdinalIgnoreCase);
                    foreach (string folder in folders)
                    {
                        string name = Path.GetFileName(folder);
                        if (status.TryGetValue(name, out ModStatusEntry entry))
                        {
                            string stateLabel = entry.State;
                            if (entry.State == "LOADED") loaded++;
                            else if (entry.State == "ERROR") errors++;
                            else if (entry.State == "DISABLED") disabled++;
                            if (!string.IsNullOrEmpty(entry.Error))
                            {
                                stateLabel += "  " + entry.Error;
                            }
                            text.AppendLine("[" + stateLabel + "] " + name);
                        }
                        else
                        {
                            unknown++;
                            text.AppendLine("[NOT LOADED / NO STATUS] " + name);
                        }
                    }
                    if (folders.Count == 0)
                    {
                        text.AppendLine("No mod folders in:");
                        text.AppendLine(ModsRoot);
                    }
                }
            }
            catch (Exception e)
            {
                text.AppendLine("Could not scan mods: " + e.Message);
            }

            text.AppendLine();
            text.AppendLine("Loaded: " + loaded + "   Error: " + errors +
                            "   Disabled: " + disabled + "   No status: " + unknown);
            text.AppendLine("Mods switch: " + (_modsEnabled ? "ON" : "OFF"));
            text.AppendLine();
            text.AppendLine("Status is written by the game after loading mods.");
            text.AppendLine("Launch the game with MODS ON once to refresh it.");

            var scroll = new ScrollView(this);
            var label = new TextView(this)
            {
                Text = text.ToString(),
                TextSize = 12f
            };
            label.SetTextColor(global::Android.Graphics.Color.White);
            label.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
            scroll.AddView(label);

            new AlertDialog.Builder(this)
                .SetTitle("Mods")
                .SetView(scroll)
                .SetPositiveButton("关闭", (sender, args) => { })
                .Show();
        }

        private void UpdateStorageStatus()
        {
            if (_storageStatus == null)
            {
                return;
            }
            bool granted = HasStorageAccess();
            if (granted)
            {
                EnsureExternalFolders();
                _storageStatus.Text = "MODS/MAPS  " + ExternalRoot;
                _storageStatus.SetTextColor(global::Android.Graphics.Color.ParseColor("#5E9E97"));
            }
            else
            {
                _storageStatus.Text = "STORAGE  tap to allow Mods / Levels";
                _storageStatus.SetTextColor(global::Android.Graphics.Color.ParseColor("#D08A4A"));
            }
        }

        private void EnsureExternalFolders()
        {
            try
            {
                Directory.CreateDirectory(ExternalRoot);
                Directory.CreateDirectory(Path.Combine(ExternalRoot, "Levels"));
                Directory.CreateDirectory(Path.Combine(ExternalRoot, "Mods"));
                string readme = Path.Combine(ExternalRoot, "README.txt");
                if (!File.Exists(readme))
                {
                    File.WriteAllText(readme,
                        "Duck Game Rebuilt\r\n" +
                        "=================\r\n\r\n" +
                        "Levels/ : put .lev map files here\r\n" +
                        "Mods/   : put Duck Game mod folders here\r\n\r\n" +
                        "Both folders are read when the game launches.\r\n");
                }
            }
            catch (Exception e)
            {
                global::Android.Util.Log.Warn("DuckGameAndroid",
                    "Could not create external folders: " + e.Message);
            }
        }

        public override void OnRequestPermissionsResult(
            int requestCode, string[] permissions, Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            UpdateStorageStatus();
        }

        private void UpdateHostIp()
        {
            if (_hostIp == null)
            {
                return;
            }
            try
            {
                var wifi = (WifiManager)GetSystemService(global::Android.Content.Context.WifiService);
                int ip = wifi?.ConnectionInfo?.IpAddress ?? 0;
                if (ip != 0)
                {
                    string address = (ip & 0xFF) + "." + ((ip >> 8) & 0xFF) + "." +
                                     ((ip >> 16) & 0xFF) + "." + ((ip >> 24) & 0xFF);
                    _hostIp.Text = "HOST IP  " + address + ":1337";
                    return;
                }
            }
            catch
            {
            }
            _hostIp.Text = "HOST IP  check Wi-Fi settings";
        }

        private void JoinPressed()
        {
            string address = (_ipInput.Text ?? string.Empty).Trim();
            // IMEs in Chinese mode often produce full-width punctuation.
            address = address
                .Replace('\u3002', '.')
                .Replace('\uFF1A', ':')
                .Replace('\uFF0C', ',')
                .Replace(" ", string.Empty);
            if (string.IsNullOrEmpty(address))
            {
                Toast.MakeText(this, "Enter host IP, e.g. 192.168.1.100:1337",
                    ToastLength.Short)?.Show();
                _ipInput.RequestFocus();
                return;
            }
            if (!address.Contains(":"))
            {
                address += ":1337";
            }
            var prefs = GetSharedPreferences(Prefs, FileCreationMode.Private);
            prefs.Edit().PutString("last_ip", address).Apply();
            StartGame("join", address);
        }

        private void StartGame(string mode, string joinAddress)
        {
            try
            {
                var keyboard = (InputMethodManager)GetSystemService(InputMethodService);
                keyboard?.HideSoftInputFromWindow(_ipInput.WindowToken, 0);
            }
            catch
            {
            }

            if (!HasStorageAccess())
            {
                Toast.MakeText(this,
                    "Storage access not granted: Mods/Levels use private storage.",
                    ToastLength.Long)?.Show();
            }

            var intent = new Intent(this, typeof(MainActivity));
            intent.PutExtra("duckgame_mode", mode);
            intent.PutExtra("duckgame_mods", _modsEnabled);
            if (!string.IsNullOrEmpty(joinAddress))
            {
                intent.PutExtra("duckgame_ip", joinAddress);
            }
            StartActivity(intent);
            Finish();
        }
    }
}
