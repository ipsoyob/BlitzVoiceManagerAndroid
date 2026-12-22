using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Media;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using Uri = Android.Net.Uri;
using Orientation = Android.Widget.Orientation;
using Stream = System.IO.Stream;

namespace BlitzVoiceManager.Android
{
    [Activity(Label = "Blitz Voice Manager", MainLauncher = true, ScreenOrientation = ScreenOrientation.Portrait)]
    public class MainActivity : Activity
    {
        private const string ManifestUrl = "https://github.com/ipsoyob/blitz-voice-packs/raw/refs/heads/main/packs.json";
        private const string AndroidVersionUrl = "https://github.com/ipsoyob/blitz-voice-packs/raw/refs/heads/main/android_version.json";
        private const string AppVersion = "1.1";
        private const string PrefsName = "BlitzVoicePrefs";
        private const int ReqShizukuCode = 2001;
        private const int ReqPickLocalFile = 2002;

        private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = true })
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        private readonly List<RemotePack> _packs = new();
        private readonly List<RemotePack> _customPacks = new();
        private RemotePack? _selectedPack;
        private string _activeTab = "author";
        private Button _tabAuthorBtn = null!;
        private Button _tabForBlitzBtn = null!;
        private TextView _forBlitzDisclaimer = null!;
        private MediaPlayer? _player;
        private Button? _activePlayBtn;
        private string? _remoteApkUrl;

        private TextView _shizukuStatusText = null!;
        private Button _shizukuBtn = null!;
        private TextView _activeModText = null!;
        private TextView _logText = null!;
        private ProgressBar _progressBar = null!;
        private LinearLayout _packsContainer = null!;
        private Button _installBtn = null!;
        private Button _restoreBtn = null!;
        private Button _syncBtn = null!;
        private Button _addLocalBtn = null!;
        private Button _updateAppBtn = null!;

        private string _cacheDir = "";
        private string _customPacksDir = "";

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            try
            {
                _cacheDir = System.IO.Path.Combine(CacheDir!.AbsolutePath, "Packs");
                _customPacksDir = System.IO.Path.Combine(FilesDir!.AbsolutePath, "CustomPacks");
                Directory.CreateDirectory(_cacheDir);
                Directory.CreateDirectory(_customPacksDir);
                _http.DefaultRequestHeaders.UserAgent.ParseAdd("BlitzVoiceManager-Android/1.0");

                LoadCustomPacks();
                BuildUI();
                UpdateStatusUI();
                _ = SyncPacksAsync();
                _ = CheckForAppUpdateAsync();
            }
            catch (Exception ex)
            {
                var errView = new TextView(this) { Text = "Ошибка запуска:\n" + ex };
                errView.SetTextColor(Color.Red);
                errView.SetPadding(30, 120, 30, 30);
                SetContentView(errView);
            }
        }

        protected override void OnResume()
        {
            base.OnResume();
            UpdateStatusUI();
        }
        private void BuildUI()
        {
            var root = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical
            };
            root.SetBackgroundColor(Color.ParseColor("#121417"));
            root.SetPadding(36, 110, 36, 36);

            var header = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            header.SetGravity(GravityFlags.CenterVertical);
            var title = new TextView(this)
            {
                Text = "⚡ BLITZ VOICE MANAGER",
                TextSize = 17,
                Typeface = Typeface.DefaultBold
            };
            title.SetTextColor(Color.ParseColor("#F3F4F6"));
            header.AddView(title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            _updateAppBtn = new Button(this)
            {
                Text = "↑ Обнова",
                TextSize = 11,
                Visibility = ViewStates.Gone
            };
            _updateAppBtn.SetTextColor(Color.ParseColor("#FF8C00"));
            _updateAppBtn.SetBackgroundColor(Color.Transparent);
            _updateAppBtn.SetPadding(8, 0, 8, 0);
            _updateAppBtn.Click += async (_, _) => await DownloadAndInstallApkAsync();
            header.AddView(_updateAppBtn);

            var tgBtn = new TextView(this)
            {
                Text = "@putin_blitz",
                TextSize = 13
            };
            tgBtn.SetTextColor(Color.ParseColor("#FF8C00"));
            tgBtn.Click += (_, _) =>
            {
                try { StartActivity(new Intent(Intent.ActionView, Uri.Parse("https://t.me/putin_blitz"))); } catch { }
            };
            header.AddView(tgBtn);
            root.AddView(header);

            var shizukuCard = CreateCard();
            var shLabel = new TextView(this) { Text = "ДОСТУП К ПАПКЕ ИГРЫ (SHIZUKU)", TextSize = 11, Typeface = Typeface.DefaultBold };
            shLabel.SetTextColor(Color.ParseColor("#9CA3AF"));
            shizukuCard.AddView(shLabel);

            _shizukuStatusText = new TextView(this) { Text = "Проверка Shizuku...", TextSize = 13 };
            _shizukuStatusText.SetTextColor(Color.ParseColor("#E5E7EB"));
            _shizukuStatusText.SetPadding(0, 10, 0, 18);
            shizukuCard.AddView(_shizukuStatusText);

            _shizukuBtn = CreateButton("⚡ Подключить Shizuku", false);
            _shizukuBtn.Click += (_, _) => RequestShizukuAccess();
            shizukuCard.AddView(_shizukuBtn);
            root.AddView(shizukuCard);

            var statusCard = CreateCard();
            var stLabel = new TextView(this) { Text = "ТЕКУЩИЙ СТАТУС", TextSize = 11, Typeface = Typeface.DefaultBold };
            stLabel.SetTextColor(Color.ParseColor("#9CA3AF"));
            statusCard.AddView(stLabel);

            _activeModText = new TextView(this) { Text = "Активно: Оригинальная озвучка", TextSize = 16, Typeface = Typeface.DefaultBold };
            _activeModText.SetTextColor(Color.ParseColor("#10B981"));
            _activeModText.SetPadding(0, 8, 0, 8);
            statusCard.AddView(_activeModText);

            var hint = new TextView(this)
            {
                Text = "В настройках игры выключи «Национальную озвучку экипажа».",
                TextSize = 12
            };
            hint.SetTextColor(Color.ParseColor("#9CA3AF"));
            statusCard.AddView(hint);
            root.AddView(statusCard);

            var listHeader = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            listHeader.SetGravity(GravityFlags.CenterVertical);
            listHeader.SetPadding(4, 18, 4, 10);
            var listTitle = new TextView(this) { Text = "БИБЛИОТЕКА ОЗВУЧЕК", TextSize = 12, Typeface = Typeface.DefaultBold };
            listTitle.SetTextColor(Color.ParseColor("#9CA3AF"));
            listHeader.AddView(listTitle, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            _addLocalBtn = new Button(this) { Text = "+ Свой файл", TextSize = 12 };
            _addLocalBtn.SetTextColor(Color.ParseColor("#10B981"));
            _addLocalBtn.SetBackgroundColor(Color.Transparent);
            _addLocalBtn.SetPadding(12, 4, 16, 4);
            _addLocalBtn.SetMinHeight(0);
            _addLocalBtn.SetMinimumHeight(0);
            _addLocalBtn.Click += (_, _) => OpenLocalFilePicker();
            listHeader.AddView(_addLocalBtn);

            _syncBtn = new Button(this) { Text = "↻ Обновить", TextSize = 12 };
            _syncBtn.SetTextColor(Color.ParseColor("#FF8C00"));
            _syncBtn.SetBackgroundColor(Color.Transparent);
            _syncBtn.SetPadding(12, 4, 4, 4);
            _syncBtn.SetMinHeight(0);
            _syncBtn.SetMinimumHeight(0);
            _syncBtn.Click += async (_, _) => await SyncPacksAsync();
            listHeader.AddView(_syncBtn);
            root.AddView(listHeader);

            var tabsRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            tabsRow.SetPadding(0, 0, 0, 14);

            _tabAuthorBtn = new Button(this) { Text = "⚡ Наши озвучки", TextSize = 12, Typeface = Typeface.DefaultBold };
            _tabAuthorBtn.SetAllCaps(false);
            _tabAuthorBtn.SetPadding(16, 14, 16, 14);
            _tabAuthorBtn.SetMinHeight(0);
            _tabAuthorBtn.SetMinimumHeight(0);
            _tabAuthorBtn.Click += (_, _) => SwitchTab("author");
            tabsRow.AddView(_tabAuthorBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            var tabSpacer = new View(this);
            tabsRow.AddView(tabSpacer, new LinearLayout.LayoutParams(16, 1));

            _tabForBlitzBtn = new Button(this) { Text = "🌐 ForBlitz", TextSize = 12, Typeface = Typeface.DefaultBold };
            _tabForBlitzBtn.SetAllCaps(false);
            _tabForBlitzBtn.SetPadding(16, 14, 16, 14);
            _tabForBlitzBtn.SetMinHeight(0);
            _tabForBlitzBtn.SetMinimumHeight(0);
            _tabForBlitzBtn.Click += (_, _) => SwitchTab("forblitz");
            tabsRow.AddView(_tabForBlitzBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            root.AddView(tabsRow);

            _forBlitzDisclaimer = new TextView(this)
            {
                Text = "⚠️ Моды в этом разделе взяты с ForBlitz от сторонних авторов. Автор проги не несёт ответственности за возможные баги после обнов игры — если что-то пойдёт не так, нажми «↺ Сток».",
                TextSize = 11,
                Visibility = ViewStates.Gone
            };
            var discBg = new GradientDrawable();
            discBg.SetColor(Color.ParseColor("#2A2117"));
            discBg.SetCornerRadius(14f);
            discBg.SetStroke(2, Color.ParseColor("#78350F"));
            _forBlitzDisclaimer.Background = discBg;
            _forBlitzDisclaimer.SetTextColor(Color.ParseColor("#FBBF24"));
            _forBlitzDisclaimer.SetPadding(20, 14, 20, 14);
            var discLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            discLp.SetMargins(0, 0, 0, 14);
            _forBlitzDisclaimer.LayoutParameters = discLp;
            root.AddView(_forBlitzDisclaimer);

            UpdateTabsUI();

            var scroll = new ScrollView(this);
            _packsContainer = new LinearLayout(this) { Orientation = Orientation.Vertical };
            scroll.AddView(_packsContainer);
            root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));

            _installBtn = CreateButton("ВЫБЕРИ ОЗВУЧКУ ИЗ СПИСКА", true);
            _installBtn.Enabled = false;
            _installBtn.Alpha = 0.5f;
            _installBtn.Click += async (_, _) => await InstallSelectedPackAsync();
            root.AddView(_installBtn);

            var bottomRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            bottomRow.SetPadding(0, 14, 0, 10);
            _restoreBtn = CreateButton("↺ Сток", false);
            _restoreBtn.Click += async (_, _) => await RestoreBackupAsync();
            bottomRow.AddView(_restoreBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            var spacer = new View(this);
            bottomRow.AddView(spacer, new LinearLayout.LayoutParams(20, 1));

            var launchBtn = CreateButton("▶ Запустить игру", false);
            launchBtn.Click += (_, _) => LaunchGame();
            bottomRow.AddView(launchBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            root.AddView(bottomRow);

            _progressBar = new ProgressBar(this, null, global::Android.Resource.Attribute.ProgressBarStyleHorizontal)
            {
                Max = 100,
                Visibility = ViewStates.Gone
            };
            root.AddView(_progressBar);

            _logText = new TextView(this) { Text = "Готов к работе.", TextSize = 12 };
            _logText.SetTextColor(Color.ParseColor("#9CA3AF"));
            _logText.SetPadding(4, 6, 4, 0);
            root.AddView(_logText);

            SetContentView(root);
        }

        private LinearLayout CreateCard()
        {
            var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
            var gd = new GradientDrawable();
            gd.SetColor(Color.ParseColor("#1A1D24"));
            gd.SetCornerRadius(24f);
            gd.SetStroke(2, Color.ParseColor("#2A2F3A"));
            card.Background = gd;
            card.SetPadding(30, 24, 30, 24);
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 18, 0, 0);
            card.LayoutParameters = lp;
            return card;
        }

        private Button CreateButton(string text, bool isPrimary)
        {
            var btn = new Button(this)
            {
                Text = text,
                TextSize = 13,
                Typeface = isPrimary ? Typeface.DefaultBold : Typeface.Default
            };
            btn.SetAllCaps(false);
            var gd = new GradientDrawable();
            gd.SetColor(Color.ParseColor(isPrimary ? "#FF8C00" : "#252A34"));
            gd.SetCornerRadius(20f);
            btn.Background = gd;
            btn.SetTextColor(Color.ParseColor(isPrimary ? "#111317" : "#F3F4F6"));
            btn.SetPadding(24, 22, 24, 22);
            return btn;
        }

        private Java.Lang.Class? GetShizukuClass()
        {
            try
            {
                return ClassLoader?.LoadClass("rikka.shizuku.Shizuku");
            }
            catch
            {
                global::Android.Runtime.JNIEnv.ExceptionClear();
                return null;
            }
        }

        private bool PingShizuku()
        {
            try
            {
                var cls = GetShizukuClass();
                if (cls == null) return false;
                var m = cls.GetDeclaredMethod("pingBinder");
                var res = m.Invoke(null);
                return res is Java.Lang.Boolean b && b.BooleanValue();
            }
            catch { return false; }
        }

        private bool CheckShizukuPermission()
        {
            try
            {
                var cls = GetShizukuClass();
                if (cls == null) return false;
                var m = cls.GetDeclaredMethod("checkSelfPermission");
                var res = m.Invoke(null);
                return res is Java.Lang.Integer i && i.IntValue() == (int)Permission.Granted;
            }
            catch { return false; }
        }

        private void RequestShizukuAccess()
        {
            try
            {
                if (!PingShizuku())
                {
                    SetLog("Shizuku не запущен! Сначала открой Shizuku и нажми «Запустить».");
                    var launchShizuku = PackageManager?.GetLaunchIntentForPackage("moe.shizuku.privileged.api");
                    if (launchShizuku != null) StartActivity(launchShizuku);
                    return;
                }

                if (CheckShizukuPermission())
                {
                    UpdateStatusUI();
                    SetLog("Shizuku уже подключён!");
                }
                else
                {
                    var cls = GetShizukuClass()!;
                    var m = cls.GetDeclaredMethod("requestPermission", Java.Lang.Integer.Type!);
                    m.Invoke(null, new Java.Lang.Object[] { new Java.Lang.Integer(ReqShizukuCode) });
                }
            }
            catch (Exception ex)
            {
                SetLog("Ошибка Shizuku: " + ex.Message);
            }
        }

        private bool IsShizukuReady() => PingShizuku() && CheckShizukuPermission();

        private void UpdateStatusUI()
        {
            var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
            string activeMod = prefs.GetString("ActiveMod", "Оригинальная озвучка")!;
            _activeModText.Text = $"Активно: {activeMod}";
            _activeModText.SetTextColor(Color.ParseColor(activeMod == "Оригинальная озвучка" ? "#10B981" : "#FF8C00"));

            if (IsShizukuReady())
            {
                _shizukuStatusText.Text = "✓ Shizuku активен и разрешён";
                _shizukuStatusText.SetTextColor(Color.ParseColor("#10B981"));
                _shizukuBtn.Text = "✓ Shizuku подключён";
            }
            else if (PingShizuku())
            {
                _shizukuStatusText.Text = "Shizuku запущен, нужно выдать разрешение";
                _shizukuStatusText.SetTextColor(Color.ParseColor("#F59E0B"));
                _shizukuBtn.Text = "⚡ Разрешить доступ в Shizuku";
            }
            else
            {
                _shizukuStatusText.Text = "Shizuku не запущен (запусти его в приложении Shizuku)";
                _shizukuStatusText.SetTextColor(Color.ParseColor("#EF4444"));
                _shizukuBtn.Text = "⚡ Открыть / Подключить Shizuku";
            }
        }
        private void OpenLocalFilePicker()
        {
            try
            {
                var intent = new Intent(Intent.ActionOpenDocument);
                intent.AddCategory(Intent.CategoryOpenable);
                intent.SetType("*/*");
                StartActivityForResult(intent, ReqPickLocalFile);
            }
            catch (Exception ex)
            {
                SetLog("Ошибка открытия проводника: " + ex.Message);
            }
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode != ReqPickLocalFile || resultCode != Result.Ok || data?.Data == null) return;

            try
            {
                var uri = data.Data;
                string fileName = "custom_pack.zip";
                using (var cursor = ContentResolver?.Query(uri, null, null, null, null))
                {
                    if (cursor != null && cursor.MoveToFirst())
                    {
                        int nameIdx = cursor.GetColumnIndex(IOpenableColumns.DisplayName);
                        if (nameIdx >= 0) fileName = cursor.GetString(nameIdx) ?? fileName;
                    }
                }

                string ext = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
                if (ext != ".zip" && ext != ".dvpl")
                {
                    SetLog("Выбери файл формата .zip или .dvpl!");
                    return;
                }

                string savedPath = System.IO.Path.Combine(_customPacksDir, $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{fileName}");
                using (var src = ContentResolver!.OpenInputStream(uri)!)
                using (var dst = File.Create(savedPath))
                {
                    src.CopyTo(dst);
                }

                string packName = System.IO.Path.GetFileNameWithoutExtension(fileName);
                _customPacks.Insert(0, new RemotePack
                {
                    Name = packName,
                    Description = $"Локальный файл ({fileName})",
                    Url = savedPath,
                    IsLocal = true
                });

                SaveCustomPacks();
                RenderPacksList();
                SetLog($"Добавлен свой пак: «{packName}»");
            }
            catch (Exception ex)
            {
                SetLog("Ошибка добавления файла: " + ex.Message);
            }
        }

        private void LoadCustomPacks()
        {
            try
            {
                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                string? json = prefs.GetString("CustomPacksJson", null);
                if (string.IsNullOrWhiteSpace(json)) return;

                var list = JsonSerializer.Deserialize<List<RemotePack>>(json);
                _customPacks.Clear();
                if (list != null)
                {
                    foreach (var p in list)
                    {
                        if (File.Exists(p.Url))
                        {
                            p.IsLocal = true;
                            _customPacks.Add(p);
                        }
                    }
                }
            }
            catch { }
        }

        private void SaveCustomPacks()
        {
            try
            {
                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                string json = JsonSerializer.Serialize(_customPacks);
                prefs.Edit()!.PutString("CustomPacksJson", json)!.Apply();
            }
            catch { }
        }

        private async Task SyncPacksAsync()
        {
            try
            {
                SetLog("Загрузка списка озвучек с GitHub...");
                string json = await _http.GetStringAsync($"{ManifestUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");
                var list = JsonSerializer.Deserialize<List<RemotePack>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                _packs.Clear();
                if (list != null) _packs.AddRange(list);

                RenderPacksList();
                SetLog($"Загружено озвучек: {_packs.Count}");
            }
            catch (Exception ex)
            {
                SetLog("Ошибка сети: " + ex.Message);
            }
        }

                private void SwitchTab(string tab)
        {
            _activeTab = tab;
            UpdateTabsUI();
            RenderPacksList();
        }

        private void UpdateTabsUI()
        {
            bool isAuthor = _activeTab == "author";

            var bgAuthor = new GradientDrawable();
            bgAuthor.SetColor(Color.ParseColor(isAuthor ? "#FF8C00" : "#1A1D24"));
            bgAuthor.SetCornerRadius(14f);
            if (!isAuthor) bgAuthor.SetStroke(2, Color.ParseColor("#2E3440"));
            _tabAuthorBtn.Background = bgAuthor;
            _tabAuthorBtn.SetTextColor(Color.ParseColor(isAuthor ? "#111317" : "#9CA3AF"));

            var bgFb = new GradientDrawable();
            bgFb.SetColor(Color.ParseColor(!isAuthor ? "#FF8C00" : "#1A1D24"));
            bgFb.SetCornerRadius(14f);
            if (isAuthor) bgFb.SetStroke(2, Color.ParseColor("#2E3440"));
            _tabForBlitzBtn.Background = bgFb;
            _tabForBlitzBtn.SetTextColor(Color.ParseColor(!isAuthor ? "#111317" : "#9CA3AF"));

            _forBlitzDisclaimer.Visibility = isAuthor ? ViewStates.Gone : ViewStates.Visible;
        }

        private void RenderPacksList()
        {
            _packsContainer.RemoveAllViews();
            bool isForBlitzTab = _activeTab == "forblitz";

            var filteredRemote = _packs.Where(p =>
                isForBlitzTab
                    ? string.Equals(p.Source, "forblitz", StringComparison.OrdinalIgnoreCase)
                    : !string.Equals(p.Source, "forblitz", StringComparison.OrdinalIgnoreCase));

            var allPacks = isForBlitzTab
                ? filteredRemote.ToList()
                : _customPacks.Concat(filteredRemote).ToList();

            foreach (var pack in allPacks)
            {
                var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                row.SetGravity(GravityFlags.CenterVertical);
                var gd = new GradientDrawable();
                gd.SetColor(Color.ParseColor("#1A1D24"));
                gd.SetCornerRadius(18f);
                bool isSel = _selectedPack?.Name == pack.Name && _selectedPack?.Url == pack.Url;
                gd.SetStroke(isSel ? 4 : 2, Color.ParseColor(isSel ? "#FF8C00" : "#2E3440"));
                row.Background = gd;
                row.SetPadding(24, 18, 18, 18);
                var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
                lp.SetMargins(0, 0, 0, 14);
                row.LayoutParameters = lp;

                var info = new LinearLayout(this) { Orientation = Orientation.Vertical };
                var nameTxt = new TextView(this)
                {
                    Text = pack.IsLocal ? $"📁 {pack.Name}" : pack.Name,
                    TextSize = 15,
                    Typeface = Typeface.DefaultBold
                };
                nameTxt.SetTextColor(Color.ParseColor("#F3F4F6"));
                info.AddView(nameTxt);

                if (!string.IsNullOrWhiteSpace(pack.Description))
                {
                    var descTxt = new TextView(this) { Text = pack.Description, TextSize = 12 };
                    descTxt.SetTextColor(Color.ParseColor("#9CA3AF"));
                    info.AddView(descTxt);
                }

                row.AddView(info, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

                if (pack.IsLocal)
                {
                    var delBtn = new Button(this) { Text = "✕", TextSize = 15 };
                    delBtn.SetTextColor(Color.ParseColor("#EF4444"));
                    var delBg = new GradientDrawable();
                    delBg.SetColor(Color.ParseColor("#252A34"));
                    delBg.SetCornerRadius(14f);
                    delBtn.Background = delBg;
                    delBtn.SetPadding(0, 0, 0, 0);
                    delBtn.SetMinWidth(0);
                    delBtn.SetMinimumWidth(0);
                    delBtn.SetMinHeight(0);
                    delBtn.SetMinimumHeight(0);
                    delBtn.Gravity = GravityFlags.Center;
                    delBtn.Click += (_, _) =>
                    {
                        try { if (File.Exists(pack.Url)) File.Delete(pack.Url); } catch { }
                        _customPacks.Remove(pack);
                        if (_selectedPack == pack)
                        {
                            _selectedPack = null;
                            _installBtn.Text = "ВЫБЕРИ ОЗВУЧКУ ИЗ СПИСКА";
                            _installBtn.Enabled = false;
                            _installBtn.Alpha = 0.5f;
                        }
                        SaveCustomPacks();
                        RenderPacksList();
                        SetLog($"Удалён локальный пак: {pack.Name}");
                    };
                    row.AddView(delBtn, new LinearLayout.LayoutParams(84, 84));
                }
                else if (!string.IsNullOrWhiteSpace(pack.PreviewUrl))
                {
                    var playBtn = new Button(this) { Text = "▶", TextSize = 16 };
                    playBtn.SetTextColor(Color.ParseColor("#FF8C00"));
                    var playBg = new GradientDrawable();
                    playBg.SetColor(Color.ParseColor("#252A34"));
                    playBg.SetCornerRadius(14f);
                    playBtn.Background = playBg;
                    playBtn.SetPadding(0, 0, 0, 0);
                    playBtn.SetMinWidth(0);
                    playBtn.SetMinimumWidth(0);
                    playBtn.SetMinHeight(0);
                    playBtn.SetMinimumHeight(0);
                    playBtn.Gravity = GravityFlags.Center;
                    playBtn.Click += async (_, _) => await TogglePreviewAsync(pack, playBtn);
                    row.AddView(playBtn, new LinearLayout.LayoutParams(96, 84));
                }

                row.Click += (_, _) =>
                {
                    _selectedPack = pack;
                    _installBtn.Text = $"УСТАНОВИТЬ: {pack.Name.ToUpper()}";
                    _installBtn.Enabled = true;
                    _installBtn.Alpha = 1f;
                    RenderPacksList();
                };

                _packsContainer.AddView(row);
            }
        }
        
        private async Task TogglePreviewAsync(RemotePack pack, Button btn)
        {
            if (_player != null)
            {
                bool same = _activePlayBtn == btn;
                _player.Stop();
                _player.Release();
                _player = null;
                if (_activePlayBtn != null) _activePlayBtn.Text = "▶";
                _activePlayBtn = null;
                if (same) return;
            }

            try
            {
                btn.Text = "⏳";
                string localMp3 = System.IO.Path.Combine(_cacheDir, $"{Math.Abs(pack.Name.GetHashCode())}_preview.mp3");
                if (!File.Exists(localMp3))
                {
                    var bytes = await _http.GetByteArrayAsync(pack.PreviewUrl);
                    await File.WriteAllBytesAsync(localMp3, bytes);
                }

                _player = new MediaPlayer();
                _player.SetDataSource(localMp3);
                _player.Completion += (_, _) => RunOnUiThread(() => { btn.Text = "▶"; _activePlayBtn = null; });
                _player.Prepare();
                _player.Start();
                btn.Text = "⏹";
                _activePlayBtn = btn;
            }
            catch
            {
                btn.Text = "▶";
                SetLog("Не удалось загрузить превью.");
            }
        }

        private string? FindInstalledGameDataDir()
        {
            string[] pkgs = { "com.tanksblitz", "ru.lestagames.tanksblitz", "net.wargaming.wot.blitz" };
            foreach (var pkg in pkgs)
            {
                if (IsPackageInstalled(pkg))
                    return $"/storage/emulated/0/Android/data/{pkg}/files/packs/WwiseSound";
            }
            return null;
        }

        private int RunShizukuPipeFile(string sourceFilePath, string targetFilePath)
        {
            var cls = GetShizukuClass() ?? throw new Exception("Shizuku API не загружен.");
            var strArrClass = Java.Lang.Object.FromArray(Array.Empty<string>())!.Class;
            var strClass = Java.Lang.Class.FromType(typeof(Java.Lang.String));

            var method = cls.GetDeclaredMethod("newProcess", strArrClass, strArrClass, strClass);
            method.Accessible = true;

            string dir = System.IO.Path.GetDirectoryName(targetFilePath)!.Replace("\\", "/");
            string rawTarget = targetFilePath.Replace("/storage/emulated/0/", "/data/media/0/");
            string rawDir = System.IO.Path.GetDirectoryName(rawTarget)!.Replace("\\", "/");

            string cmd =
                $"if [ \"$(id -u)\" = \"0\" ] && [ -d \"/data/media/0/Android/data\" ]; then " +
                $"mkdir -p \"{rawDir}\" && cat > \"{rawTarget}\" && chmod 664 \"{rawTarget}\" && restorecon \"{rawTarget}\" 2>/dev/null || true; " +
                $"else " +
                $"mkdir -p \"{dir}\" && cat > \"{targetFilePath}\"; " +
                $"fi";

            var cmdArr = Java.Lang.Object.FromArray(new[] { "sh", "-c", cmd })!;
            var proc = method.Invoke(null, new Java.Lang.Object[] { cmdArr, null!, null! })!;

            var getOutputStream = proc.Class.GetMethod("getOutputStream");
            var javaOut = (Java.IO.OutputStream)getOutputStream.Invoke(proc)!;

            byte[] fileBytes = File.ReadAllBytes(sourceFilePath);
            javaOut.Write(fileBytes);
            javaOut.Flush();
            javaOut.Close();

            var waitFor = proc.Class.GetMethod("waitFor");
            var codeObj = waitFor.Invoke(proc);
            return codeObj is Java.Lang.Integer code ? code.IntValue() : -1;
        }


        private async Task ApplyViaShizukuAsync(string ruSourceFile, string ruOldSourceFile)
        {
            string? wwiseRoot = FindInstalledGameDataDir();
            if (wwiseRoot == null)
                throw new Exception("Клиент Tanks Blitz / WoT Blitz не найден на телефоне.");

            await Task.Run(() =>
            {
                int c1 = RunShizukuPipeFile(ruSourceFile, $"{wwiseRoot}/ru/voiceover_crew.bnk.dvpl");
                if (c1 != 0) throw new Exception($"Ошибка записи в ru (код {c1})");

                int c2 = RunShizukuPipeFile(ruSourceFile, $"{wwiseRoot}/common/ru/voiceover_crew.bnk.dvpl");
                if (c2 != 0) throw new Exception($"Ошибка записи в common/ru (код {c2})");

                int c3 = RunShizukuPipeFile(ruOldSourceFile, $"{wwiseRoot}/common/ru_old/voiceover_crew.bnk.dvpl");
                if (c3 != 0) throw new Exception($"Ошибка записи в common/ru_old (код {c3})");
            });
        }


        private async Task InstallSelectedPackAsync()
        {
            if (_selectedPack == null) return;
            if (!IsShizukuReady())
            {
                SetLog("Сначала подключи Shizuku!");
                RequestShizukuAccess();
                return;
            }

            try
            {
                _installBtn.Enabled = false;
                _progressBar.Visibility = ViewStates.Visible;
                _progressBar.Progress = 25;
                SetLog(_selectedPack.IsLocal ? $"Чтение {_selectedPack.Name}..." : $"Скачивание {_selectedPack.Name}...");

                byte[] data;
                if (_selectedPack.IsLocal)
                {
                    if (!File.Exists(_selectedPack.Url))
                    {
                        SetLog("Ошибка: локальный файл не найден.");
                        return;
                    }
                    data = await File.ReadAllBytesAsync(_selectedPack.Url);
                }
                else
                {
                    string downloadUrl = _selectedPack.Url.Replace("/blob/", "/raw/");
                    data = await _http.GetByteArrayAsync(downloadUrl);
                }

                if (data.Length < 100)
                {
                    SetLog($"Ошибка: пустой файл ({data.Length} байт).");
                    return;
                }

                _progressBar.Progress = 60;
                string sharedTmp = System.IO.Path.Combine(ExternalCacheDir!.AbsolutePath, "mod_voice.dvpl");

                bool isZip = data[0] == 0x50 && data[1] == 0x4B;
                if (isZip)
                {
                    string zipPath = System.IO.Path.Combine(_cacheDir, "mod.zip");
                    string extractDir = System.IO.Path.Combine(_cacheDir, "extracted");
                    if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);

                    await File.WriteAllBytesAsync(zipPath, data);
                    ZipFile.ExtractToDirectory(zipPath, extractDir);

                    var dvplFile = Directory.GetFiles(extractDir, "voiceover_crew.bnk.dvpl", SearchOption.AllDirectories).FirstOrDefault();
                    if (dvplFile == null)
                    {
                        SetLog("Ошибка: в архиве нет voiceover_crew.bnk.dvpl");
                        return;
                    }
                    File.Copy(dvplFile, sharedTmp, true);
                }
                else
                {
                    await File.WriteAllBytesAsync(sharedTmp, data);
                }

                _progressBar.Progress = 85;
                SetLog("Установка во все папки игры через Shizuku...");
                await ApplyViaShizukuAsync(sharedTmp, sharedTmp);

                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                prefs.Edit()!.PutString("ActiveMod", _selectedPack.Name)!.Apply();
                UpdateStatusUI();

                _progressBar.Progress = 100;
                SetLog($"Готово! Озвучка «{_selectedPack.Name}» установлена.");
            }
            catch (Exception ex)
            {
                SetLog("Ошибка: " + ex.Message);
            }
            finally
            {
                _installBtn.Enabled = true;
                _progressBar.Visibility = ViewStates.Gone;
            }
        }
        private async Task RestoreBackupAsync()
        {
            if (!IsShizukuReady())
            {
                SetLog("Сначала подключи Shizuku!");
                RequestShizukuAccess();
                return;
            }

            try
            {
                SetLog("Восстановление оригинальной озвучки (ru + ru_old)...");
                string stockRu = System.IO.Path.Combine(ExternalCacheDir!.AbsolutePath, "stock_ru.dvpl");
                string stockRuOld = System.IO.Path.Combine(ExternalCacheDir!.AbsolutePath, "stock_ru_old.dvpl");

                using (var s1 = Assets!.Open("ru_voiceover_crew.bnk.dvpl"))
                using (var d1 = File.Create(stockRu))
                    await s1.CopyToAsync(d1);

                using (var s2 = Assets!.Open("ru_old_voiceover_crew.bnk.dvpl"))
                using (var d2 = File.Create(stockRuOld))
                    await s2.CopyToAsync(d2);

                await ApplyViaShizukuAsync(stockRu, stockRuOld);

                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                prefs.Edit()!.PutString("ActiveMod", "Оригинальная озвучка")!.Apply();
                UpdateStatusUI();
                SetLog("Оригинальная озвучка восстановлена!");
            }
            catch (Exception ex)
            {
                SetLog("Ошибка отката: " + ex.Message);
            }
        }

        private void LaunchGame()
        {
            string[] pkgs = { "com.tanksblitz", "ru.lestagames.tanksblitz", "net.wargaming.wot.blitz" };
            foreach (var pkg in pkgs)
            {
                var launch = PackageManager?.GetLaunchIntentForPackage(pkg);
                if (launch != null)
                {
                    StartActivity(launch);
                    return;
                }
            }
            SetLog("Клиент Tanks Blitz / WoT Blitz не найден на устройстве.");
        }

        private bool IsPackageInstalled(string pkg)
        {
            try { PackageManager?.GetPackageInfo(pkg, 0); return true; }
            catch { return false; }
        }

        private void SetLog(string msg) => RunOnUiThread(() => _logText.Text = msg);

        private async Task CheckForAppUpdateAsync()
        {
            try
            {
                string json = await _http.GetStringAsync($"{AndroidVersionUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");
                var info = JsonSerializer.Deserialize<RemoteAppVersion>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (info == null || string.IsNullOrWhiteSpace(info.Version) || string.IsNullOrWhiteSpace(info.ApkUrl)) return;

                if (Version.TryParse(info.Version.Trim(), out var remoteVer) &&
                    Version.TryParse(AppVersion, out var localVer) &&
                    remoteVer > localVer)
                {
                    _remoteApkUrl = info.ApkUrl.Trim();
                    RunOnUiThread(() =>
                    {
                        _updateAppBtn.Text = $"↑ v{info.Version.Trim()}";
                        _updateAppBtn.Visibility = ViewStates.Visible;
                    });
                }
            }
            catch { }
        }

        private async Task DownloadAndInstallApkAsync()
        {
            if (string.IsNullOrEmpty(_remoteApkUrl)) return;
            try
            {
                _updateAppBtn.Enabled = false;
                _progressBar.Visibility = ViewStates.Visible;
                _progressBar.Progress = 30;
                SetLog("Скачиваю новую версию приложения...");

                string updDir = System.IO.Path.Combine(CacheDir!.AbsolutePath, "Updates");
                Directory.CreateDirectory(updDir);
                string apkPath = System.IO.Path.Combine(updDir, "update.apk");

                var bytes = await _http.GetByteArrayAsync(_remoteApkUrl);
                await File.WriteAllBytesAsync(apkPath, bytes);
                _progressBar.Progress = 100;

                var file = new Java.IO.File(apkPath);
                var apkUri = AndroidX.Core.Content.FileProvider.GetUriForFile(this, "com.putinblitz.voicemanager.fileprovider", file);

                var installIntent = new Intent(Intent.ActionView);
                installIntent.SetDataAndType(apkUri, "application/vnd.android.package-archive");
                installIntent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
                StartActivity(installIntent);
                SetLog("Запущен установщик обновления.");
            }
            catch (Exception ex)
            {
                SetLog("Ошибка обновления: " + ex.Message);
            }
            finally
            {
                _updateAppBtn.Enabled = true;
                _progressBar.Visibility = ViewStates.Gone;
            }
        }

        private sealed class RemotePack
        {
         public string Name { get; set; } = "";
         public string Description { get; set; } = "";
         public string Url { get; set; } = "";
         public string Source { get; set; } = "";

         [JsonPropertyName("preview_url")]
         public string PreviewUrl { get; set; } = "";

         public bool IsLocal { get; set; }
        }


        private sealed class RemoteAppVersion
        {
            public string Version { get; set; } = "";

            [JsonPropertyName("apk_url")]
            public string ApkUrl { get; set; } = "";
        }
    }
}
