using UnityEngine;

namespace RunningGame.UI
{
    /// <summary>
    /// UI 音效播放器（悬停 / 点击）。
    /// 每个场景里已有一个挂在本组件上的 "UiSfx" 对象，用来配置音效片段；
    /// 音量统一在 Assets/Resources/UiSfxSettings 资产里调节。
    /// 真正发声的是一条跨场景常驻的全局 AudioSource，这样点击"开始/关卡/继续"等会立刻切场景的按钮时，
    /// 点击音不会被场景卸载截断。其它 UI 声音统一通过静态方法 PlayHoverSound / PlayClickSound 调用。
    ///
    /// 方案 E′ 的音效层（见 approval.md §2.3）：
    /// - 悬停音 pitch 在 0.96 ~ 1.04 之间随机，点击音 pitch 在 0.93 ~ 1.07 之间随机；
    ///   滑块刻度音不随机，pitch 恒为 1。
    /// - 去重按类别分窗口：悬停 0.15 s、点击 0.05 s，窗口内重复触发只响一次。
    ///   计时一律用 unscaled 时间（4 个面板在 timeScale = 0 下照常去重），
    ///   音量仍然乘 GameAudioManager.SfxMultiplier，音效仍然忽略 AudioListener.pause。
    /// - 发声走同一条常驻对象上的固定小池（UiSfxPitchPool），不同 pitch 的一次性音效互不打断。
    /// </summary>
    public class UiSfxPlayer : MonoBehaviour
    {
        [HideInInspector] public AudioSource source; // 旧字段，保留用于兼容场景数据
        public AudioClip hoverClip;
        public AudioClip clickClip;
        [HideInInspector] public float volume = 0.7f; // 旧字段，音量已迁移到 UiSfxSettings

        private const string SettingsResourcePath = "UiSfxSettings";
        private const float DefaultHoverVolume = 0.35f;
        private const float DefaultClickVolume = 0.6f;

        /// <summary>不做音高随机时使用的 pitch（滑块刻度音保持原样，恒为 1）。</summary>
        private const float NeutralPitch = 1f;

        private static AudioSource _globalSource;
        private static UiSfxPitchPool _globalPool;
        private static AudioClip _hoverClip;
        private static AudioClip _clickClip;
        private static UiSfxSettings _settings;
        private static bool _settingsLoaded;

        // 去重用的上次播放时刻：unscaled 时间，暂停（timeScale = 0）时也照真实时间推进。
        // 初始值取负无穷，保证第一次触发一定响。
        private static float _lastHoverTime = float.NegativeInfinity;
        private static float _lastClickTime = float.NegativeInfinity;

        private void Awake()
        {
            // 场景里的 "UiSfx" 负责把片段登记给全局播放器。
            if (hoverClip != null) _hoverClip = hoverClip;
            if (clickClip != null) _clickClip = clickClip;
            EnsureGlobalSource();
        }

        private static void EnsureGlobalSource()
        {
            if (_globalSource != null) return;

            LoadSettings();

            var go = new GameObject("UiSfxPlayer (Global)");
            DontDestroyOnLoad(go);

            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            // 胜利结算会用 AudioListener.pause 做全局静音，UI 音效需要忽略暂停才能照常播放。
            src.ignoreListenerPause = true;

            _globalSource = src;

            // 同一个常驻对象上再挂一个固定大小的小池，让不同 pitch 的一次性音效互不打断。
            _globalPool = go.AddComponent<UiSfxPitchPool>();
            _globalPool.Initialize();
        }

        private static void LoadSettings()
        {
            if (_settingsLoaded) return;
            _settingsLoaded = true;
            _settings = Resources.Load<UiSfxSettings>(SettingsResourcePath);
        }

        private static float HoverVolume
        {
            get
            {
                LoadSettings();
                return _settings != null ? _settings.hoverVolume : DefaultHoverVolume;
            }
        }

        private static float ClickVolume
        {
            get
            {
                LoadSettings();
                return _settings != null ? _settings.clickVolume : DefaultClickVolume;
            }
        }

        public void PlayHover() => PlayHoverClip();
        public void PlayClick() => PlayClickClip();

        public static void PlayHoverSound() => PlayHoverClip();
        public static void PlayClickSound() => PlayClickClip();
        public static void PlaySliderTickSound()
        {
            LoadSettings();
            if (_settings == null || _settings.sliderTickClip == null) return;
            // 滑块刻度音保持原样：不随机 pitch、不做去重。
            Play(_settings.sliderTickClip, _settings.sliderTickVolume, NeutralPitch);
        }

        /// <summary>
        /// 播放悬停音：pitch 在 0.96 ~ 1.04 之间随机，
        /// 并按 0.15 s 的 unscaled 时间窗去重（同一时间窗内只响一次）。
        /// </summary>
        private static void PlayHoverClip()
        {
            float now = Time.unscaledTime;
            if (now - _lastHoverTime < ButtonFeelDefaults.HoverDedupeWindow) return;
            _lastHoverTime = now;

            float pitch = UnityEngine.Random.Range(ButtonFeelDefaults.HoverPitchMin, ButtonFeelDefaults.HoverPitchMax);
            Play(_hoverClip, HoverVolume, pitch);
        }

        /// <summary>
        /// 播放点击音：pitch 在 0.93 ~ 1.07 之间随机，
        /// 并按 0.05 s 的 unscaled 时间窗去重（同一时间窗内只响一次）。
        /// </summary>
        private static void PlayClickClip()
        {
            float now = Time.unscaledTime;
            if (now - _lastClickTime < ButtonFeelDefaults.ClickDedupeWindow) return;
            _lastClickTime = now;

            float pitch = UnityEngine.Random.Range(ButtonFeelDefaults.ClickPitchMin, ButtonFeelDefaults.ClickPitchMax);
            Play(_clickClip, ClickVolume, pitch);
        }

        /// <summary>
        /// 真正的发声：从固定小池里取一个空闲的 AudioSource，
        /// 先设好 pitch 再播放，音量仍然乘全局 SFX 倍率。播放路径零分配。
        /// </summary>
        private static void Play(AudioClip clip, float volume, float pitch)
        {
            EnsureGlobalSource();
            if (clip == null) return;

            AudioSource src = _globalPool != null ? _globalPool.GetFree() : _globalSource;
            if (src == null) return;

            src.pitch = pitch;
            src.PlayOneShot(clip, Mathf.Clamp01(volume * GameAudioManager.SfxMultiplier));
        }
    }
}
