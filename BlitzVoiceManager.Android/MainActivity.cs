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
        private const string AdConfigUrl = "https://github.com/ipsoyob/blitz-voice-packs/raw/refs/heads/main/ad.json";
        private const string AppVersion = "2.1";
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

        private TextView _versionBadgeText = null!;

        private string _region = "RU";
        private LinearLayout _regionRuBtn = null!;
        private LinearLayout _regionEuBtn = null!;

        private ScrollView _packsScroll = null!;
        private bool _isRouletteSpinning = false;
        private Button _rndBtn = null!;

        private HashSet<string> _favorites = new(StringComparer.OrdinalIgnoreCase);
        private string _searchQuery = "";
        private RemoteAdConfig _adConfig = new();
        private Bitmap? _statsBitmap;
        private Bitmap? _promoBitmap;
        private Bitmap? _ruIconBmp;
        private Bitmap? _euIconBmp;

        private EditText _searchInput = null!;
        private TextView _ssdHeaderBtn = null!;
        private TextView _shizukuBadgeText = null!;
        private TextView _shizukuActionBtn = null!;
        private TextView _statsPacksCount = null!;
        private TextView _statsFavsCount = null!;
        private ImageView _statsBgImage = null!;

        private LinearLayout _miniPlayerCard = null!;
        private TextView _miniPlayerTitle = null!;
        private TextView _miniPlayerTime = null!;
        private ProgressBar _miniPlayerProgress = null!;
        private string? _playingPackName;
        private Handler? _playerHandler;
        private System.Threading.CancellationTokenSource? _previewCts;
        private string _accentHex = "#FF8C00";
        private static readonly string[] AccentPalette = { "#FF8C00", "#10B981", "#8B5CF6", "#0EA5E9", "#EC4899" };

        private Action? _playerTickRunnable;

        private FrameLayout _promoBannerContainer = null!;
        private ImageView _promoBgImage = null!;
        private TextView _promoBadgeView = null!;
        private TextView _promoGoBtn = null!;
        private TextView _promoTitleView = null!;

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
                _http.DefaultRequestHeaders.UserAgent.ParseAdd("BlitzVoiceManager-Android/2.1");
                
                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                _accentHex = prefs.GetString("AccentColor", "#FF8C00") ?? "#FF8C00";
                
                _region = prefs.GetString("Region", "RU") ?? "RU";
                if (_region != "EU") _region = "RU";

                LoadFavorites();
                LoadCustomPacks();
                LoadEmbeddedBanners();
                BuildUI();
                UpdateStatusUI();
                _ = SyncPacksAsync();
                _ = CheckForAppUpdateAsync();
                _ = LoadAdConfigAsync();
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
            HideSystemStatusBar();
        }

        private void HideSystemStatusBar()
        {
            if (Window == null) return;
#pragma warning disable CA1422
            Window.AddFlags(WindowManagerFlags.Fullscreen);
#pragma warning restore CA1422
            if (OperatingSystem.IsAndroidVersionAtLeast(28) && Window.Attributes != null)
            {
                Window.Attributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
            }
            if (OperatingSystem.IsAndroidVersionAtLeast(30) && Window.InsetsController != null)
            {
                Window.InsetsController.Hide(WindowInsets.Type.StatusBars());
                Window.InsetsController.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
            }
            else if (Window.DecorView != null)
            {
#pragma warning disable CS0618, CA1422
                Window.DecorView.SystemUiVisibility = (StatusBarVisibility)(
                    SystemUiFlags.Fullscreen |
                    SystemUiFlags.ImmersiveSticky |
                    SystemUiFlags.LayoutStable |
                    SystemUiFlags.LayoutFullscreen);
#pragma warning restore CS0618, CA1422
            }
        }



        private void BuildUI()
        {
            var root = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical
            };
            root.SetBackgroundColor(Color.ParseColor("#121417"));
            root.SetPadding(28, 28, 28, 20);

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

            _ssdHeaderBtn = new TextView(this) { Text = "💾 SSD • 0%", TextSize = 11, Typeface = Typeface.DefaultBold };
            _ssdHeaderBtn.SetTextColor(Color.ParseColor("#FF8C00"));
            var ssdBg = new GradientDrawable();
            ssdBg.SetColor(Color.ParseColor("#261D14"));
            ssdBg.SetCornerRadius(14f);
            ssdBg.SetStroke(2, Color.ParseColor("#FF8C00"));
            _ssdHeaderBtn.Background = ssdBg;
            _ssdHeaderBtn.SetPadding(16, 6, 16, 6);
            var ssdLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            ssdLp.SetMargins(0, 0, 14, 0);
            _ssdHeaderBtn.LayoutParameters = ssdLp;
            _ssdHeaderBtn.Click += (_, _) => OpenUrl("https://yoomoney.ru/fundraise/1MC7V66STTN.261224");
            header.AddView(_ssdHeaderBtn);
            
            var colorBtn = new TextView(this) { Text = "🎨", TextSize = 14 };
            colorBtn.SetPadding(10, 4, 10, 4);
            colorBtn.Click += (_, _) => CycleAccentColor();
            header.AddView(colorBtn);

            var helpBtn = new TextView(this) { Text = " ? ", TextSize = 13, Typeface = Typeface.DefaultBold };
            helpBtn.SetTextColor(Color.ParseColor("#9CA3AF"));
            helpBtn.SetPadding(8, 4, 12, 4);
            helpBtn.Click += (_, _) => ShowAboutDialog();
            header.AddView(helpBtn);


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

            var statusCard = CreateCard();
            var statusTopRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            statusTopRow.SetGravity(GravityFlags.CenterVertical);

            _shizukuBadgeText = new TextView(this)
            {
                Text = "● Проверка Shizuku...",
                TextSize = 11.5f,
                Typeface = Typeface.DefaultBold
            };
            _shizukuBadgeText.SetTextColor(Color.ParseColor("#9CA3AF"));
            statusTopRow.AddView(_shizukuBadgeText, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            _shizukuActionBtn = new TextView(this)
            {
                Text = "Подключить →",
                TextSize = 11.5f,
                Typeface = Typeface.DefaultBold
            };
            _shizukuActionBtn.SetTextColor(Color.ParseColor("#FF8C00"));
            _shizukuActionBtn.SetPadding(12, 4, 4, 4);
            _shizukuActionBtn.Click += (_, _) => RequestShizukuAccess();
            statusTopRow.AddView(_shizukuActionBtn);
            statusCard.AddView(statusTopRow);

                        var activeRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            activeRow.SetGravity(GravityFlags.CenterVertical);
            activeRow.SetPadding(0, 8, 0, 4);

            _activeModText = new TextView(this)
            {
                Text = "Активно: Оригинальная озвучка",
                TextSize = 15.0f,
                Typeface = Typeface.DefaultBold
            };
            _activeModText.SetTextColor(Color.ParseColor("#10B981"));
            activeRow.AddView(_activeModText, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            LinearLayout MakeRegionPill(Bitmap? bmp, string label, string regCode)
            {
                var pill = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                pill.SetGravity(GravityFlags.CenterVertical);
                pill.SetPadding(14, 6, 16, 6);
                if (bmp != null)
                {
                    var iv = new ImageView(this);
                    iv.SetImageBitmap(bmp);
                    var ivLp = new LinearLayout.LayoutParams(34, 34);
                    ivLp.SetMargins(0, 0, 8, 0);
                    pill.AddView(iv, ivLp);
                }
                var tv = new TextView(this) { Text = label, TextSize = 11f, Typeface = Typeface.DefaultBold };
                pill.AddView(tv);
                pill.Click += (_, _) => SwitchRegion(regCode);
                return pill;
            }

            var regBox = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _regionRuBtn = MakeRegionPill(_ruIconBmp, "RU", "RU");
            regBox.AddView(_regionRuBtn);

            var regSpacer = new View(this);
            regBox.AddView(regSpacer, new LinearLayout.LayoutParams(8, 1));

            _regionEuBtn = MakeRegionPill(_euIconBmp, "EU", "EU");
            regBox.AddView(_regionEuBtn);

            activeRow.AddView(regBox);
            statusCard.AddView(activeRow);


            var hint = new TextView(this)
            {
                Text = "В настройках игры выключи «Национальную озвучку экипажа».",
                TextSize = 11
            };
            hint.SetTextColor(Color.ParseColor("#9CA3AF"));
            statusCard.AddView(hint);
            root.AddView(statusCard);

            // Баннер статистики с M48 Patton
            var statsFrame = new FrameLayout(this);
            var statsGd = new GradientDrawable();
            statsGd.SetColor(Color.ParseColor("#1A1D24"));
            statsGd.SetCornerRadius(20f);
            statsGd.SetStroke(2, Color.ParseColor("#2A2F3A"));
            statsFrame.Background = statsGd;
            statsFrame.ClipToOutline = true;
            var statsLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 142);
            statsLp.SetMargins(0, 14, 0, 0);
            statsFrame.LayoutParameters = statsLp;

            _statsBgImage = new ImageView(this);
            _statsBgImage.SetScaleType(ImageView.ScaleType.CenterCrop);
            if (_statsBitmap != null) _statsBgImage.SetImageBitmap(_statsBitmap);
            statsFrame.AddView(_statsBgImage, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

            var statsOverlay = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            statsOverlay.SetGravity(GravityFlags.CenterVertical);
            statsOverlay.SetPadding(28, 12, 28, 12);

            var col1 = new LinearLayout(this) { Orientation = Orientation.Vertical };
            _statsPacksCount = new TextView(this) { Text = "🎵 0", TextSize = 16, Typeface = Typeface.DefaultBold };
            _statsPacksCount.SetTextColor(Color.White);
            var col1Lbl = new TextView(this) { Text = "Паков в базе", TextSize = 11 };
            col1Lbl.SetTextColor(Color.ParseColor("#D1D5DB"));
            col1.AddView(_statsPacksCount);
            col1.AddView(col1Lbl);
            var c1Lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            c1Lp.SetMargins(0, 0, 44, 0);
            statsOverlay.AddView(col1, c1Lp);

            var col2 = new LinearLayout(this) { Orientation = Orientation.Vertical };
            _statsFavsCount = new TextView(this) { Text = $"♥ {_favorites.Count}", TextSize = 16, Typeface = Typeface.DefaultBold };
            _statsFavsCount.SetTextColor(Color.ParseColor("#F87171"));
            var col2Lbl = new TextView(this) { Text = "В избранном", TextSize = 11 };
            col2Lbl.SetTextColor(Color.ParseColor("#D1D5DB"));
            col2.AddView(_statsFavsCount);
            col2.AddView(col2Lbl);
            statsOverlay.AddView(col2);

            statsFrame.AddView(statsOverlay);
            root.AddView(statsFrame);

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

                        var searchBox = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            searchBox.SetGravity(GravityFlags.CenterVertical);
            var searchGd = new GradientDrawable();
            searchGd.SetColor(Color.ParseColor("#1E222B"));
            searchGd.SetCornerRadius(16f);
            searchGd.SetStroke(2, Color.ParseColor("#2A2F3A"));
            searchBox.Background = searchGd;
            searchBox.SetPadding(20, 8, 20, 8);
            var searchLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            searchLp.SetMargins(0, 0, 0, 10);
            searchBox.LayoutParameters = searchLp;

            var searchIcon = new TextView(this) { Text = "🔍 ", TextSize = 13 };
            searchIcon.SetTextColor(Color.ParseColor("#9CA3AF"));
            searchBox.AddView(searchIcon);

            _searchInput = new EditText(this) { Hint = "Поиск озвучки...", TextSize = 13 };
            _searchInput.SetSingleLine(true);

            _searchInput.SetHintTextColor(Color.ParseColor("#6B7280"));
            _searchInput.SetTextColor(Color.ParseColor("#F3F4F6"));
            _searchInput.SetBackgroundColor(Color.Transparent);
            _searchInput.SetPadding(4, 4, 4, 4);
            _searchInput.TextChanged += (_, e) =>
            {
                _searchQuery = e.Text?.ToString() ?? "";
                RenderPacksList();
            };
            searchBox.AddView(_searchInput, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

                        _rndBtn = new Button(this)
            {
                Text = "🎲 Рандом",
                TextSize = 11.5f,
                Typeface = Typeface.DefaultBold
            };
            _rndBtn.SetAllCaps(false);
            _rndBtn.SetTextColor(Color.ParseColor(_accentHex));
            var rndGd = new GradientDrawable();
            rndGd.SetColor(Color.ParseColor("#261D14"));
            rndGd.SetCornerRadius(12f);
            rndGd.SetStroke(2, Color.ParseColor(_accentHex));
            _rndBtn.Background = rndGd;
            _rndBtn.SetPadding(18, 6, 18, 6);
            _rndBtn.SetMinHeight(0);
            _rndBtn.SetMinimumHeight(0);
            _rndBtn.Click += async (_, _) => await SpinRouletteAsync();
            searchBox.AddView(_rndBtn);
            root.AddView(searchBox);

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
                Text = "⚠️ Моды с ForBlitz от сторонних авторов. При багах после обновы игры нажми «↺ Сток».",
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

            _packsScroll = new ScrollView(this);
            _packsContainer = new LinearLayout(this) { Orientation = Orientation.Vertical };
            _packsScroll.AddView(_packsContainer);
            root.AddView(_packsScroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));

                        // Мини-плеер прослушки
            _miniPlayerCard = new LinearLayout(this) { Orientation = Orientation.Horizontal, Visibility = ViewStates.Gone };
            _miniPlayerCard.SetGravity(GravityFlags.CenterVertical);
            var mpGd = new GradientDrawable();
            mpGd.SetColor(Color.ParseColor("#1E222B"));
            mpGd.SetCornerRadius(16f);
            mpGd.SetStroke(2, Color.ParseColor("#FF8C00"));
            _miniPlayerCard.Background = mpGd;
            _miniPlayerCard.SetPadding(18, 12, 18, 12);
            var mpLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            mpLp.SetMargins(0, 8, 0, 8);
            _miniPlayerCard.LayoutParameters = mpLp;

            var stopMiniBtn = new TextView(this) { Text = "⏹", TextSize = 13, Gravity = GravityFlags.Center };
            stopMiniBtn.SetTextColor(Color.ParseColor("#111317"));
            var stopBg = new GradientDrawable();
            stopBg.SetColor(Color.ParseColor("#FF8C00"));
            stopBg.SetCornerRadius(24f);
            stopMiniBtn.Background = stopBg;
            var stopLp = new LinearLayout.LayoutParams(54, 54);
            stopLp.SetMargins(0, 0, 16, 0);
            stopMiniBtn.Click += (_, _) => StopPreview();
            _miniPlayerCard.AddView(stopMiniBtn, stopLp);

            var mpInfo = new LinearLayout(this) { Orientation = Orientation.Vertical };
            var mpTopRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _miniPlayerTitle = new TextView(this) { Text = "Пример озвучки", TextSize = 12, Typeface = Typeface.DefaultBold };
            _miniPlayerTitle.SetTextColor(Color.ParseColor("#F3F4F6"));
            _miniPlayerTitle.SetSingleLine(true);
            mpTopRow.AddView(_miniPlayerTitle, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            _miniPlayerTime = new TextView(this) { Text = "00:00 / 00:07", TextSize = 10.5f };
            _miniPlayerTime.SetTextColor(Color.ParseColor("#9CA3AF"));
            mpTopRow.AddView(_miniPlayerTime);
            mpInfo.AddView(mpTopRow);

            _miniPlayerProgress = new ProgressBar(this, null, global::Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = 100, Progress = 0 };
            _miniPlayerProgress.ProgressTintList = global::Android.Content.Res.ColorStateList.ValueOf(Color.ParseColor("#FF8C00"));
            var progLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 14);
            progLp.SetMargins(0, 6, 0, 0);
            mpInfo.AddView(_miniPlayerProgress, progLp);

            _miniPlayerCard.AddView(mpInfo, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            root.AddView(_miniPlayerCard);

            // Баннер «НА ЗАКАЗ»
            // Баннер «НА ЗАКАЗ»
            _promoBannerContainer = new FrameLayout(this);
            var promoGd = new GradientDrawable();
            promoGd.SetColor(Color.ParseColor("#221C35"));
            promoGd.SetCornerRadius(20f);
            promoGd.SetStroke(2, Color.ParseColor("#8B5CF6"));
            _promoBannerContainer.Background = promoGd;
            _promoBannerContainer.ClipToOutline = true;
            _promoBannerContainer.SetMinimumHeight(182);
            var promoLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            promoLp.SetMargins(0, 10, 0, 12);
            _promoBannerContainer.LayoutParameters = promoLp;
            _promoBannerContainer.Click += (_, _) => OpenUrl(_adConfig.Promo.Url);

            _promoBgImage = new ImageView(this);
            _promoBgImage.SetScaleType(ImageView.ScaleType.CenterCrop);
            if (_promoBitmap != null) _promoBgImage.SetImageBitmap(_promoBitmap);
            _promoBannerContainer.AddView(_promoBgImage, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 182));


            var promoContent = new LinearLayout(this) { Orientation = Orientation.Vertical };
            promoContent.SetGravity(GravityFlags.CenterVertical);
            promoContent.SetPadding(24, 12, 24, 12);

            var promoTopLine = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            promoTopLine.SetGravity(GravityFlags.CenterVertical);

            _promoBadgeView = new TextView(this) { Text = "НА ЗАКАЗ", TextSize = 9.5f, Typeface = Typeface.DefaultBold };
            _promoBadgeView.SetTextColor(Color.White);
            var badgeBg = new GradientDrawable();
            badgeBg.SetColor(Color.ParseColor("#8B5CF6"));
            badgeBg.SetCornerRadius(10f);
            _promoBadgeView.Background = badgeBg;
            _promoBadgeView.SetPadding(12, 3, 12, 3);
            var bLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            bLp.SetMargins(0, 0, 12, 0);
            promoTopLine.AddView(_promoBadgeView, bLp);

            _promoGoBtn = new TextView(this) { Text = "Заказать →", TextSize = 10.5f, Typeface = Typeface.DefaultBold };
            _promoGoBtn.SetTextColor(Color.White);
            var goBg = new GradientDrawable();
            goBg.SetColor(Color.ParseColor("#8B5CF6"));
            goBg.SetCornerRadius(10f);
            _promoGoBtn.Background = goBg;
            _promoGoBtn.SetPadding(14, 4, 14, 4);
            promoTopLine.AddView(_promoGoBtn);
            promoContent.AddView(promoTopLine);

            _promoTitleView = new TextView(this) { Text = "Заказать свой\nпак озвучки от 200 ₽", TextSize = 13, Typeface = Typeface.DefaultBold };
            _promoTitleView.SetTextColor(Color.White);
            _promoTitleView.SetPadding(0, 4, 0, 0);
            promoContent.AddView(_promoTitleView);

            _promoBannerContainer.AddView(promoContent);
            root.AddView(_promoBannerContainer);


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

            var row2 = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            row2.SetPadding(0, 10, 0, 6);
            var reviewsBtn = CreateButton("⭐ Отзывы и прайс", false);
            reviewsBtn.Click += (_, _) => OpenUrl(_adConfig.ReviewsUrl);
            row2.AddView(reviewsBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            row2.AddView(new View(this), new LinearLayout.LayoutParams(14, 1));

            var shareBtn = CreateButton("🔗 Поделиться", false);
            shareBtn.Click += (_, _) => ShareApp();
            row2.AddView(shareBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            root.AddView(row2);


            _progressBar = new ProgressBar(this, null, global::Android.Resource.Attribute.ProgressBarStyleHorizontal)
            {
                Max = 100,
                Visibility = ViewStates.Gone
            };
            root.AddView(_progressBar);

            var logBox = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            logBox.SetGravity(GravityFlags.CenterVertical);
            var logGd = new GradientDrawable();
            logGd.SetColor(Color.ParseColor("#1A1D24"));
            logGd.SetCornerRadius(14f);
            logGd.SetStroke(2, Color.ParseColor("#2E3440"));
            logBox.Background = logGd;
            logBox.SetPadding(18, 10, 14, 10);
            var logLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            logLp.SetMargins(0, 8, 0, 0);
            logBox.LayoutParameters = logLp;

            _logText = new TextView(this) { Text = "● Готов к работе.", TextSize = 11.5f, Typeface = Typeface.DefaultBold };
            _logText.SetTextColor(Color.ParseColor("#D1D5DB"));
            _logText.SetSingleLine(true);
            logBox.AddView(_logText, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

            // Плашка версии «● v2.0 • Актуально» как на ПК
            _versionBadgeText = new TextView(this)
            {
                Text = $"● v{AppVersion} • Актуально",
                TextSize = 10.5f,
                Typeface = Typeface.DefaultBold
            };
            _versionBadgeText.SetTextColor(Color.ParseColor("#10B981"));
            var verGd = new GradientDrawable();
            verGd.SetColor(Color.ParseColor("#252A34"));
            verGd.SetCornerRadius(10f);
            verGd.SetStroke(2, Color.ParseColor("#2E3440"));
            _versionBadgeText.Background = verGd;
            _versionBadgeText.SetPadding(12, 4, 12, 4);
            var verLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            verLp.SetMargins(10, 0, 0, 0);
            logBox.AddView(_versionBadgeText, verLp);

            root.AddView(logBox);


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
                    _ = m.Invoke(null, new Java.Lang.Object[] { new Java.Lang.Integer(ReqShizukuCode) });
                }
            }
            catch (Exception ex)
            {
                SetLog("Ошибка Shizuku: " + ex.Message);
            }
        }

        private bool IsShizukuReady() => PingShizuku() && CheckShizukuPermission();
        private string ActiveModPrefKey => _region == "EU" ? "ActiveMod_EU" : "ActiveMod";


        private void SwitchRegion(string reg)
        {
            if (_region == reg) return;
            _region = reg;
            var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
            prefs.Edit()!.PutString("Region", _region)!.Apply();
            UpdateStatusUI();
            UpdateInstallButtonState();
            SetLog($"Регион переключён на {_region} ({(_region == "EU" ? "WoT Blitz" : "Tanks Blitz")}).");
        }

        private void UpdateRegionButtonsUI()
        {
            if (_regionRuBtn == null || _regionEuBtn == null) return;
            bool isEu = _region == "EU";

            var ruBg = new GradientDrawable();
            ruBg.SetColor(Color.ParseColor(!isEu ? _accentHex : "#252A34"));
            ruBg.SetCornerRadius(10f);
            _regionRuBtn.Background = ruBg;
            (_regionRuBtn.GetChildAt(_regionRuBtn.ChildCount - 1) as TextView)?.SetTextColor(Color.ParseColor(!isEu ? "#111317" : "#9CA3AF"));

            var euBg = new GradientDrawable();
            euBg.SetColor(Color.ParseColor(isEu ? _accentHex : "#252A34"));
            euBg.SetCornerRadius(10f);
            _regionEuBtn.Background = euBg;
            (_regionEuBtn.GetChildAt(_regionEuBtn.ChildCount - 1) as TextView)?.SetTextColor(Color.ParseColor(isEu ? "#111317" : "#9CA3AF"));
        }

        private void UpdateStatusUI()
        {
            UpdateRegionButtonsUI();
            var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;

            if (FindInstalledGameDataDir() == null)
            {
                _activeModText.Text = _region == "EU"
                    ? "Игра WoT Blitz (EU) не найдена"
                    : "Игра Tanks Blitz (RU) не найдена";
                _activeModText.SetTextColor(Color.ParseColor("#EF4444"));
            }
            else
            {
                string activeMod = prefs.GetString(ActiveModPrefKey, "Оригинальная озвучка")!;
                _activeModText.Text = $"Активно: {activeMod}";
                _activeModText.SetTextColor(Color.ParseColor(activeMod == "Оригинальная озвучка" ? "#10B981" : "#FF8C00"));
            }

            if (IsShizukuReady())
            {
                _shizukuBadgeText.Text = "● Shizuku подключен • Бэкап: есть";
                _shizukuBadgeText.SetTextColor(Color.ParseColor("#10B981"));
                _shizukuActionBtn.Text = "✓ Активен";
                _shizukuActionBtn.SetTextColor(Color.ParseColor("#10B981"));
            }
            else if (PingShizuku())
            {
                _shizukuBadgeText.Text = "● Shizuku ждёт разрешения";
                _shizukuBadgeText.SetTextColor(Color.ParseColor("#F59E0B"));
                _shizukuActionBtn.Text = "Разрешить →";
                _shizukuActionBtn.SetTextColor(Color.ParseColor("#FF8C00"));
            }
            else
            {
                _shizukuBadgeText.Text = "● Shizuku не запущен";
                _shizukuBadgeText.SetTextColor(Color.ParseColor("#EF4444"));
                _shizukuActionBtn.Text = "Открыть →";
                _shizukuActionBtn.SetTextColor(Color.ParseColor("#FF8C00"));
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
            var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
            string? cachedJson = prefs.GetString("CachedPacksJson", null);
            if (!string.IsNullOrWhiteSpace(cachedJson) && _packs.Count == 0)
            {
                try
                {
                    var cachedList = JsonSerializer.Deserialize<List<RemotePack>>(cachedJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (cachedList != null && cachedList.Count > 0)
                    {
                        _packs.Clear();
                        _packs.AddRange(cachedList);
                        RenderPacksList();
                    }
                }
                catch { }
            }

            try
            {
                SetLog("Синхронизация базы озвучек...");
                string json = await _http.GetStringAsync($"{ManifestUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");
                var list = JsonSerializer.Deserialize<List<RemotePack>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                if (list != null && list.Count > 0)
                {
                    _packs.Clear();
                    _packs.AddRange(list);
                    prefs.Edit()!.PutString("CachedPacksJson", json)!.Apply();
                    RenderPacksList();
                }
                SetLog($"В базе озвучек: {_packs.Count}");
            }
            catch (Exception ex)
            {
                if (_packs.Count > 0)
                    SetLog($"Офлайн-режим • загружено из кэша: {_packs.Count}");
                else
                    SetLog("Ошибка сети: " + ex.Message, true);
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

            var combined = isForBlitzTab ? filteredRemote : _customPacks.Concat(filteredRemote);
            string q = _searchQuery.Trim();
            var allPacks = combined
                .Where(p => string.IsNullOrEmpty(q) || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => _favorites.Contains(p.Name))
                .ToList();

            _statsPacksCount.Text = $"🎵 {_packs.Count + _customPacks.Count}";

            foreach (var pack in allPacks)
            {
                bool isFav = _favorites.Contains(pack.Name);
                var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                row.SetGravity(GravityFlags.CenterVertical);
                var gd = new GradientDrawable();
                gd.SetColor(Color.ParseColor("#1A1D24"));
                gd.SetCornerRadius(18f);
                bool isSel = _selectedPack?.Name == pack.Name && _selectedPack?.Url == pack.Url;
                gd.SetStroke(isSel ? 4 : 2, Color.ParseColor(isSel ? "#FF8C00" : "#2E3440"));
                row.Background = gd;
                row.SetPadding(22, 16, 16, 16);
                var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
                lp.SetMargins(0, 0, 0, 12);
                row.LayoutParameters = lp;

                var info = new LinearLayout(this) { Orientation = Orientation.Vertical };
                var nameTxt = new TextView(this)
                {
                    Text = pack.IsLocal ? $"📁 {pack.Name}" : pack.Name,
                    TextSize = 14.5f,
                    Typeface = Typeface.DefaultBold
                };
                nameTxt.SetTextColor(Color.ParseColor("#F3F4F6"));
                info.AddView(nameTxt);

                if (!string.IsNullOrWhiteSpace(pack.Description))
                {
                    var descTxt = new TextView(this) { Text = pack.Description, TextSize = 11.5f };
                    descTxt.SetTextColor(Color.ParseColor("#9CA3AF"));
                    info.AddView(descTxt);
                }

                row.AddView(info, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

                if (!pack.IsLocal && !string.IsNullOrWhiteSpace(pack.PreviewUrl))
                {
                    bool isPlayingThis = _playingPackName == pack.Name;
                    var playBtn = new Button(this) { Text = isPlayingThis ? "⏹" : "▶", TextSize = 14 };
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
                    var pLp = new LinearLayout.LayoutParams(78, 76);
                    pLp.SetMargins(0, 0, 14, 0);
                    playBtn.Click += async (_, _) => await TogglePreviewAsync(pack);
                    row.AddView(playBtn, pLp);
                }

                var favBtn = new Button(this) { Text = isFav ? "♥" : "♡", TextSize = 16 };
                favBtn.SetTextColor(Color.ParseColor(isFav ? "#FF8C00" : "#9CA3AF"));
                var favBg = new GradientDrawable();
                favBg.SetColor(Color.ParseColor("#252A34"));
                favBg.SetCornerRadius(14f);
                favBtn.Background = favBg;
                favBtn.SetPadding(0, 0, 0, 0);
                favBtn.SetMinWidth(0);
                favBtn.SetMinimumWidth(0);
                favBtn.SetMinHeight(0);
                favBtn.SetMinimumHeight(0);
                favBtn.Gravity = GravityFlags.Center;
                favBtn.Click += (_, _) =>
                {
                    if (_favorites.Contains(pack.Name)) _favorites.Remove(pack.Name);
                    else _favorites.Add(pack.Name);
                    SaveFavorites();
                    RenderPacksList();
                };
                var fLp = new LinearLayout.LayoutParams(78, 76);
                if (pack.IsLocal) fLp.SetMargins(0, 0, 14, 0);
                row.AddView(favBtn, fLp);

                if (!string.IsNullOrWhiteSpace(pack.PageUrl))
                {
                    var webBtn = new Button(this) { Text = "↗", TextSize = 15, Typeface = Typeface.DefaultBold };
                    webBtn.SetTextColor(Color.ParseColor("#F3F4F6"));
                    var webBg = new GradientDrawable();
                    webBg.SetColor(Color.ParseColor("#252A34"));
                    webBg.SetCornerRadius(14f);
                    webBtn.Background = webBg;
                    webBtn.SetPadding(0, 0, 0, 0);
                    webBtn.SetMinWidth(0);
                    webBtn.SetMinimumWidth(0);
                    webBtn.SetMinHeight(0);
                    webBtn.SetMinimumHeight(0);
                    webBtn.Gravity = GravityFlags.Center;
                    var wLp = new LinearLayout.LayoutParams(78, 76);
                    wLp.SetMargins(0, 0, 14, 0);
                    webBtn.Click += (_, _) => OpenUrl(pack.PageUrl);
                    row.AddView(webBtn, wLp);
                }


                if (pack.IsLocal)
                {
                    var delBtn = new Button(this) { Text = "✕", TextSize = 14 };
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
                    row.AddView(delBtn, new LinearLayout.LayoutParams(78, 76));
                }

                row.Click += (_, _) =>
                {
                    _selectedPack = pack;
                    _installBtn.Text = $"УСТАНОВИТЬ: {pack.Name.ToUpper()}";
                    _installBtn.Enabled = true;
                    _installBtn.Alpha = 1f;
                    UpdateInstallButtonState();
                    RenderPacksList();
                };

                _packsContainer.AddView(row);
            }
        }

        private void StopPreview()
        {
            _previewCts?.Cancel();
            _previewCts = null;
            if (_playerHandler != null && _playerTickRunnable != null)
                _playerHandler.RemoveCallbacks(_playerTickRunnable);
            if (_player != null)
            {
                try { _player.Stop(); _player.Release(); } catch { }
                _player = null;
            }
            _playingPackName = null;
            _miniPlayerCard.Visibility = ViewStates.Gone;
            RenderPacksList();
        }
        private async Task SpinRouletteAsync()
        {
            if (_isRouletteSpinning) return;
            bool isForBlitzTab = _activeTab == "forblitz";
            var filteredRemote = _packs.Where(p =>
                isForBlitzTab
                    ? string.Equals(p.Source, "forblitz", StringComparison.OrdinalIgnoreCase)
                    : !string.Equals(p.Source, "forblitz", StringComparison.OrdinalIgnoreCase));

            var pool = (isForBlitzTab ? filteredRemote : _customPacks.Concat(filteredRemote))
                .OrderByDescending(p => _favorites.Contains(p.Name))
                .ToList();

            if (pool.Count < 2) return;

            _isRouletteSpinning = true;
            _rndBtn.Enabled = false;
            StopPreview();

            try
            {
                int delay = 45;
                RemotePack chosen = pool[0];
                for (int step = 0; step < 12; step++)
                {
                    var next = pool[Random.Shared.Next(pool.Count)];
                    if (next.Name == chosen.Name && pool.Count > 1)
                        next = pool[(pool.IndexOf(next) + 1) % pool.Count];
                    chosen = next;

                    _selectedPack = chosen;
                    SetLog($"🎲 Крутим: {chosen.Name}...");
                    RenderPacksList();

                    int idx = pool.IndexOf(chosen);
                    if (idx >= 0 && _packsContainer.ChildCount > idx)
                    {
                        var child = _packsContainer.GetChildAt(idx);
                        if (child != null)
                            _packsScroll.SmoothScrollTo(0, Math.Max(0, child.Top - 120));
                    }

                    await Task.Delay(delay);
                    delay = (int)(delay * 1.18);
                }

                UpdateInstallButtonState();
                SetLog($"🎲 Выпала озвучка: «{chosen.Name}»!");
                if (!chosen.IsLocal && !string.IsNullOrWhiteSpace(chosen.PreviewUrl))
                {
                    await TogglePreviewAsync(chosen);
                }
            }
            finally
            {
                _isRouletteSpinning = false;
                _rndBtn.Enabled = true;
            }
        }


        private async Task TogglePreviewAsync(RemotePack pack)
        {
            bool same = _playingPackName == pack.Name;
            StopPreview();
            if (same) return;

            var cts = new System.Threading.CancellationTokenSource();
            _previewCts = cts;

            try
            {
                SetLog($"Загрузка примера «{pack.Name}»...");
                string localMp3 = System.IO.Path.Combine(_cacheDir, $"{Math.Abs(pack.Name.GetHashCode())}_preview.mp3");
                if (!File.Exists(localMp3))
                {
                    var bytes = await _http.GetByteArrayAsync(pack.PreviewUrl);
                    await File.WriteAllBytesAsync(localMp3, bytes);
                }

                _player = new MediaPlayer();
                _player.SetDataSource(localMp3);
                _player.Completion += (_, _) => RunOnUiThread(() =>
                {
                    StopPreview();
                    SetLog("Готов к работе.");
                });
                _player.Prepare();
                _player.Start();

                _playingPackName = pack.Name;
                _miniPlayerTitle.Text = $"{pack.Name} — Пример";
                _miniPlayerProgress.Progress = 0;
                _miniPlayerCard.Visibility = ViewStates.Visible;
                SetLog($"Играет пример: {pack.Name}");
                RenderPacksList();

                _playerHandler = new Handler(Looper.MainLooper!);
                _playerTickRunnable = () =>
                {
                    if (_player != null && _player.IsPlaying)
                    {
                        int cur = _player.CurrentPosition / 1000;
                        int tot = Math.Max(1, _player.Duration / 1000);
                        _miniPlayerTime.Text = $"{cur / 60:D2}:{cur % 60:D2} / {tot / 60:D2}:{tot % 60:D2}";
                        _miniPlayerProgress.Progress = Math.Clamp((int)((_player.CurrentPosition * 100L) / Math.Max(1, _player.Duration)), 0, 100);
                        _playerHandler.PostDelayed(_playerTickRunnable!, 200);
                    }
                };
                _playerHandler.Post(_playerTickRunnable);
            }
            catch
            {
                StopPreview();
                SetLog("Не удалось загрузить превью.");
            }
        }

        private string? FindInstalledGameDataDir()
        {
            string[] pkgs = _region == "EU"
                ? new[] { "net.wargaming.wot.blitz" }
                : new[] { "com.tanksblitz", "ru.lestagames.tanksblitz" };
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

                if (_region == "EU")
                {
                    RunShizukuPipeFile(ruOldSourceFile, $"{wwiseRoot}/en/voiceover_crew.bnk.dvpl");
                    RunShizukuPipeFile(ruOldSourceFile, $"{wwiseRoot}/common/en/voiceover_crew.bnk.dvpl");
                }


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
                prefs.Edit()!.PutString(ActiveModPrefKey, _selectedPack.Name)!.Apply();
                UpdateStatusUI();
                UpdateInstallButtonState();

                _progressBar.Progress = 100;
                SetLog($"Готово! Озвучка «{_selectedPack.Name}» установлена.");
            }
            catch (Exception ex)
            {
                SetLog("Ошибка: " + ex.Message);
            }
            finally
            {
                UpdateInstallButtonState();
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

                string assetRu = _region == "EU" ? "eu_ru_voiceover_crew.bnk.dvpl" : "ru_voiceover_crew.bnk.dvpl";
                string assetAlt = _region == "EU" ? "eu_en_voiceover_crew.bnk.dvpl" : "ru_old_voiceover_crew.bnk.dvpl";

                using (var s1 = Assets!.Open(assetRu))
                using (var d1 = File.Create(stockRu))
                    await s1.CopyToAsync(d1);

                using (var s2 = Assets!.Open(assetAlt))
                using (var d2 = File.Create(stockRuOld))
                    await s2.CopyToAsync(d2);


                await ApplyViaShizukuAsync(stockRu, stockRuOld);

                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                prefs.Edit()!.PutString(ActiveModPrefKey, "Оригинальная озвучка")!.Apply();
                UpdateStatusUI();
                UpdateInstallButtonState();
                SetLog("Оригинальная озвучка восстановлена!");
            }
            catch (Exception ex)
            {
                SetLog("Ошибка отката: " + ex.Message);
            }
        }

        private void LaunchGame()
        {
            string[] pkgs = _region == "EU"
                ? new[] { "net.wargaming.wot.blitz" }
                : new[] { "com.tanksblitz", "ru.lestagames.tanksblitz" };
            foreach (var pkg in pkgs)
            {
                var launch = PackageManager?.GetLaunchIntentForPackage(pkg);
                if (launch != null)
                {
                    StartActivity(launch);
                    return;
                }
            }
            SetLog(_region == "EU"
                ? "Клиент WoT Blitz (EU) не найден на устройстве."
                : "Клиент Tanks Blitz (RU) не найден на устройстве.");
        }

        private bool IsPackageInstalled(string pkg)
        {
            try { PackageManager?.GetPackageInfo(pkg, 0); return true; }
            catch { return false; }
        }

        private void SetLog(string msg, bool isError = false) => RunOnUiThread(() =>
        {
        _logText.Text = $"● {msg}";
        if (isError || msg.StartsWith("Ошибка") || msg.StartsWith("Не удалось") || msg.StartsWith("Сначала"))
            _logText.SetTextColor(Color.ParseColor("#F87171"));
        else if (msg.StartsWith("Готово") || msg.Contains("успешно") || msg.Contains("восстановлена") || msg.Contains("подключён"))
            _logText.SetTextColor(Color.ParseColor("#10B981"));
        else
            _logText.SetTextColor(Color.ParseColor("#E5E7EB"));
        });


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
                        _versionBadgeText.Text = $"↑ v{info.Version.Trim()} • Обновить";
                        _versionBadgeText.SetTextColor(Color.ParseColor(_accentHex));
                        _versionBadgeText.Click += async (_, _) => await DownloadAndInstallApkAsync();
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

                private void LoadEmbeddedBanners()
        {
            try { using var s1 = Assets?.Open("stats_tank.png"); if (s1 != null) _statsBitmap = BitmapFactory.DecodeStream(s1); } catch { }
            try { using var s2 = Assets?.Open("promo_collab.png"); if (s2 != null) _promoBitmap = BitmapFactory.DecodeStream(s2); } catch { }
            try { using var s3 = Assets?.Open("ru_icon.png"); if (s3 != null) _ruIconBmp = BitmapFactory.DecodeStream(s3); } catch { }
            try { using var s4 = Assets?.Open("eu_icon.png"); if (s4 != null) _euIconBmp = BitmapFactory.DecodeStream(s4); } catch { }
        }

    private void CycleAccentColor()
    {
        int idx = Array.IndexOf(AccentPalette, _accentHex);
        _accentHex = AccentPalette[(idx + 1) % AccentPalette.Length];

        var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
        prefs.Edit()!.PutString("AccentColor", _accentHex)!.Apply();

        UpdateRegionButtonsUI();
        UpdateTabsUI();
        UpdateInstallButtonState();
        RenderPacksList();
        SetLog($"Цвет акцента изменён ({_accentHex})");
    }

    private void ShowAboutDialog()
    {
        new AlertDialog.Builder(this)
            .SetTitle($"⚡ Blitz Voice Manager v{AppVersion}")!
            .SetMessage(
                "Автор: @putin_blitz\n\n" +
                "• Устанавливает озвучки в 1 клик через Shizuku без ПК.\n" +
                "• Вшитый оригинальный бэкап (ru + ru_old) для безопасного отката.\n" +
                "• Открытый исходный код и автоматическая проверка обновлений.")!
            .SetPositiveButton("GitHub (код)", (_, _) => OpenUrl("https://github.com"))!
            .SetNeutralButton("ТГК автора", (_, _) => OpenUrl("https://t.me"))!
            .SetNegativeButton("Закрыть", (_, _) => { })!
            .Show();
    }


        private void OpenUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            try { StartActivity(new Intent(Intent.ActionView, Uri.Parse(url.Trim()))); } catch { }
        }

        private void ShareApp()
        {
            try
            {
                var intent = new Intent(Intent.ActionSend);
                intent.SetType("text/plain");
                intent.PutExtra(Intent.ExtraText, "Зацени прогу с озвучками для Tanks Blitz в 1 клик на Android и ПК (160+ паков): https://ipsoyob.github.io (ТГК: https://t.me/putin_blitz)");
                StartActivity(Intent.CreateChooser(intent, "Поделиться Blitz Voice Manager"));
            }
            catch { }
        }

        private async Task LoadAdConfigAsync()
        {
            try
            {
                string json = await _http.GetStringAsync($"{AdConfigUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");
                var rootObj = new Org.Json.JSONObject(json);

                int ssdPct = rootObj.OptInt("ssd_percent", 0);
                string reviewsUrl = rootObj.OptString("reviews_url", "https://t.me");
                _adConfig.SsdPercent = ssdPct;
                _adConfig.ReviewsUrl = reviewsUrl;

                var promoObj = rootObj.OptJSONObject("promo");
                if (promoObj != null)
                {
                    _adConfig.Promo.Enabled = promoObj.OptBoolean("enabled", true);
                    _adConfig.Promo.Badge = promoObj.OptString("badge", "НА ЗАКАЗ");
                    _adConfig.Promo.Title = promoObj.OptString("title", "Заказать свой\nпак озвучки от 200 ₽");
                    _adConfig.Promo.BtnText = promoObj.OptString("btn_text", "Заказать →");
                    _adConfig.Promo.Url = promoObj.OptString("url", "https://t.me");
                    _adConfig.Promo.ImageUrl = promoObj.OptString("image_url", "");
                    _adConfig.Promo.AccentHex = promoObj.OptString("accent_hex", "#8B5CF6");
                }

                Bitmap? remoteImg = null;
                if (!string.IsNullOrWhiteSpace(_adConfig.Promo.ImageUrl))
                {
                    try
                    {
                        var bytes = await _http.GetByteArrayAsync(_adConfig.Promo.ImageUrl.Trim());
                        remoteImg = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);
                    }
                    catch { }
                }

                RunOnUiThread(() =>
                {
                    int pct = Math.Clamp(_adConfig.SsdPercent, 0, 100);
                    _ssdHeaderBtn.Text = $"💾 SSD • {pct}%";

                    if (!_adConfig.Promo.Enabled)
                    {
                        _promoBannerContainer.Visibility = ViewStates.Gone;
                        return;
                    }

                    _promoBannerContainer.Visibility = ViewStates.Visible;
                    _promoBadgeView.Text = _adConfig.Promo.Badge;
                    _promoTitleView.Text = _adConfig.Promo.Title.Replace("\\n", "\n");
                    if (!string.IsNullOrWhiteSpace(_adConfig.Promo.BtnText))
                        _promoGoBtn.Text = _adConfig.Promo.BtnText;

                    if (remoteImg != null)
                    {
                        _promoBitmap = remoteImg;
                        _promoBgImage.SetImageBitmap(remoteImg);
                    }

                    try
                    {
                        var accent = Color.ParseColor(_adConfig.Promo.AccentHex);
                        if (_promoBannerContainer.Background is GradientDrawable pGd) pGd.SetStroke(2, accent);
                        if (_promoBadgeView.Background is GradientDrawable bGd) bGd.SetColor(accent);
                        if (_promoGoBtn.Background is GradientDrawable gGd) gGd.SetColor(accent);
                    }
                    catch { }
                });
            }
            catch { }
        }

        private void LoadFavorites()
        {
            try
            {
                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                string? json = prefs.GetString("FavoritesJson", null);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    var list = JsonSerializer.Deserialize<List<string>>(json);
                    if (list != null) _favorites = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
                }
            }
            catch { }
        }

        private void SaveFavorites()
        {
            try
            {
                var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
                prefs.Edit()!.PutString("FavoritesJson", JsonSerializer.Serialize(_favorites.ToList()))!.Apply();
                _statsFavsCount.Text = $"♥ {_favorites.Count}";
            }
            catch { }
        }

    private void UpdateInstallButtonState()
    {
        if (_selectedPack == null)
        {
            _installBtn.Text = "ВЫБЕРИ ОЗВУЧКУ ИЗ СПИСКА";
            _installBtn.Enabled = false;
            _installBtn.Alpha = 0.5f;
            var gd = new GradientDrawable();
            gd.SetColor(Color.ParseColor(_accentHex));
            gd.SetCornerRadius(18f);
            _installBtn.Background = gd;
            _installBtn.SetTextColor(Color.ParseColor("#111317"));
            return;
        }

        var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
        string activeMod = prefs.GetString(ActiveModPrefKey, "Оригинальная озвучка")!;
        bool isInstalled = string.Equals(activeMod, _selectedPack.Name, StringComparison.OrdinalIgnoreCase);

        var btnGd = new GradientDrawable();
        btnGd.SetCornerRadius(18f);

        if (isInstalled)
        {
            _installBtn.Text = $"✓ УСТАНОВЛЕНО: {_selectedPack.Name.ToUpper()}";
            _installBtn.Enabled = false;
            _installBtn.Alpha = 1f;
            btnGd.SetColor(Color.ParseColor("#10B981"));
            _installBtn.SetTextColor(Color.ParseColor("#111317"));
        }
        else
        {
            _installBtn.Text = $"УСТАНОВИТЬ: {_selectedPack.Name.ToUpper()}";
            _installBtn.Enabled = true;
            _installBtn.Alpha = 1f;
            btnGd.SetColor(Color.ParseColor(_accentHex));
            _installBtn.SetTextColor(Color.ParseColor("#111317"));
        }
        _installBtn.Background = btnGd;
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

         [JsonPropertyName("page_url")]
        public string PageUrl { get; set; } = "";

        }


        private sealed class RemoteAppVersion
        {
            public string Version { get; set; } = "";

            [JsonPropertyName("apk_url")]
            public string ApkUrl { get; set; } = "";
        }

    private sealed class RemoteAdConfig
    {
    [JsonPropertyName("ssd_percent")]
    public int SsdPercent { get; set; } = 0;

    [JsonPropertyName("reviews_url")]
    public string ReviewsUrl { get; set; } = "https://t.me";

    [JsonPropertyName("promo")]
    public PromoBannerData Promo { get; set; } = new();
    }

    private sealed class PromoBannerData
    {
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("badge")]
    public string Badge { get; set; } = "НА ЗАКАЗ";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "Заказать свой\nпак озвучки от 200 ₽";

    [JsonPropertyName("btn_text")]
    public string BtnText { get; set; } = "Заказать →";

    [JsonPropertyName("url")]
    public string Url { get; set; } = "https://t.me";

    [JsonPropertyName("image_url")]
    public string ImageUrl { get; set; } = "";

    [JsonPropertyName("accent_hex")]
    public string AccentHex { get; set; } = "#8B5CF6";
    }

    }
}
