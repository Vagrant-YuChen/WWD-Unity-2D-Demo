using UnityEngine;

namespace RunningGame.UI
{
    /// <summary>
    /// 面板开合过渡组件：给「面板容器」加一段 Q 弹的缩放过渡（方案 E′ = A + C + D 的面板段）。
    /// <para>
    /// 职责边界：只负责面板容器自身的 localScale —— 弹出时从 0.92 弹到基准，
    /// 关闭时缩到 0.94 之后把面板 SetActive(false)。
    /// 不碰锚点位置、尺寸、角度，也不碰颜色、材质、音效与面板内部的按钮
    /// （按钮手感由 <see cref="ButtonFeel"/> 负责）。
    /// </para>
    /// <para>
    /// 全部时间使用 Time.unscaledDeltaTime：工程里 Panel_Pause / Panel_Options /
    /// Panel_Intro / ResultPanel 四个面板处于 timeScale = 0（ResultPanel 还额外
    /// AudioListener.pause = true），用缩放时间会让面板的开合过渡彻底卡住。
    /// 本组件因此不用协程、不依赖受缩放影响的全局时间，只在 Update 里自己累加 unscaled 步长。
    /// </para>
    /// <para>
    /// 所有手感数字一律取自 <see cref="ButtonFeelDefaults"/>（approval.md §2.3 是唯一权威）：
    /// 弹出的起始缩放、刚度、阻尼、名义时长，以及关闭的收尾缩放与时长，都不在本文件里写死。
    /// </para>
    /// <para>
    /// 缩放用一个「相对基准的系数」表示：系数 1.0 即基准缩放 _baseScale，
    /// 写入时 localScale = _baseScale × 系数。弹簧与曲线都作用在这个系数上，
    /// 因此面板无论被摆成什么尺寸，缩放关系都相对自身基准，不会被绝对数值带偏。
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ButtonFeelPanel : MonoBehaviour
    {
        [Header("目标")]
        /// <summary>
        /// 缩放施加对象；为空时使用本组件所在 GameObject 的 RectTransform。
        /// 只写它的 localScale，锚点位置、尺寸、角度一律不碰。
        /// </summary>
        public RectTransform target;

        [Header("开关")]
        /// <summary>
        /// 对象被激活时是否自动播放弹出过渡。
        /// 面板被 SetActive(true) 之后 OnEnable 会自动触发，弹出的 Q 弹效果不需要外部再调一次。
        /// </summary>
        public bool playOnEnable = true;

        /// <summary>
        /// 是否用不受 timeScale 影响的时间推进过渡。
        /// 默认 true —— 本工程的目标面板都在 timeScale = 0 下；只有将来给不冻结的面板用时才关掉。
        /// </summary>
        public bool useUnscaledTime = true;

        /// <summary>当前是否处于「已打开」状态：弹出流程已经启动、且尚未进入关闭流程。</summary>
        public bool IsOpen { get { return _isOpen; } }

        /// <summary>当前是否正在播过渡（弹出中或关闭中）。过渡结束后为 false。</summary>
        public bool IsAnimating { get { return _isAnimating; } }

        // ---- 内部常量 ----

        /// <summary>基准缩放系数：系数为 1 时缩放等于基准 _baseScale。</summary>
        private const float BaseFactor = 1f;

        /// <summary>
        /// 弹簧稳定判定容差（作用于位置偏差，即相对基准的系数）。
        /// 与速度容差分开给，是因为两者量纲不同（系数 / 秒），共用一个值会让结束时刻明显偏晚。
        /// </summary>
        private const float SettlePositionTolerance = 0.001f;

        /// <summary>弹簧稳定判定容差（作用于速度，单位为「系数 / 秒」）。</summary>
        private const float SettleVelocityTolerance = 0.02f;

        /// <summary>
        /// 兜底上限倍数：名义时长的多少倍之后强制收尾。
        /// 万一有人把阻尼改成 0 之类让弹簧不再收敛，面板也不能永远停在动画态。
        /// </summary>
        private const float OpenTimeoutScale = 2f;

        // ---- 运行时状态 ----

        /// <summary>目标 RectTransform（Awake 解析并缓存，避免每帧取组件）。</summary>
        private RectTransform _targetRect;

        /// <summary>基准缩放：Awake 捕获的面板原始 localScale。</summary>
        private Vector3 _baseScale;

        /// <summary>弹出用的弹簧，作用在「相对基准的缩放系数」上，目标恒为 1.0（即基准 _baseScale）。</summary>
        private ButtonFeelSpring _spring;

        /// <summary>当前相对基准的缩放系数。</summary>
        private float _factor = BaseFactor;

        /// <summary>弹出过渡已进行的时间（秒）。</summary>
        private float _openElapsed;

        /// <summary>关闭过渡已进行的时间（秒）。</summary>
        private float _closeElapsed;

        /// <summary>关闭过渡的起始系数。</summary>
        private float _closeFrom = BaseFactor;

        /// <summary>关闭过渡的收尾系数（等于基准 × PanelCloseTo）。</summary>
        private float _closeTo = BaseFactor;

        /// <summary>关闭动画播完后要触发的回调（只触发一次）。</summary>
        private System.Action _onClosed;

        /// <summary>是否处于打开状态。</summary>
        private bool _isOpen;

        /// <summary>是否正在播过渡。</summary>
        private bool _isAnimating;

        /// <summary>当前是否处于关闭过渡中。</summary>
        private bool _closing;

        /// <summary>是否已完成初始化（Awake 成功解析出目标后为真）。</summary>
        private bool _initialized;

        /// <summary>
        /// 初始化：解析目标、捕获基准缩放、把弹簧对齐到基准。
        /// 这里不订阅任何业务回调，面板的显隐由外部代码决定。
        /// </summary>
        private void Awake()
        {
            if (target == null) target = GetComponent<RectTransform>();
            _targetRect = target;
            if (_targetRect == null) return;

            _baseScale = _targetRect.localScale;
            _spring.Snap(BaseFactor);
            _factor = BaseFactor;
            _initialized = true;
        }

        /// <summary>
        /// 对象被激活时：按 playOnEnable 决定是否自动播弹出。
        /// 面板被 SetActive(true) 之后弹出的 Q 弹效果就来自这里。
        /// </summary>
        private void OnEnable()
        {
            if (!_initialized) return;
            if (playOnEnable) PlayOpen();
        }

        /// <summary>
        /// 关闭时把缩放复位到基准、状态归零。
        /// 防止面板被外部直接 SetActive(false) 之后停在半路（例如弹到一半被隐藏，缩放卡在 0.96）。
        /// </summary>
        private void OnDisable()
        {
            if (!_initialized) return;

            if (_targetRect != null) _targetRect.localScale = _baseScale;

            _spring.Snap(BaseFactor);
            _factor = BaseFactor;
            _openElapsed = 0f;
            _closeElapsed = 0f;
            _closeFrom = BaseFactor;
            _closeTo = BaseFactor;
            _onClosed = null;
            _isOpen = false;
            _isAnimating = false;
            _closing = false;
        }

        /// <summary>
        /// 每帧推进过渡：弹出走弹簧，关闭走单调曲线。
        /// 步长取自 unscaled（默认），因此在 timeScale = 0 的冻结面板里照常播完。
        /// </summary>
        private void Update()
        {
            if (!_initialized) return;
            if (!_isAnimating) return;

            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f) return;

            if (_closing) AdvanceClose(dt);
            else AdvanceOpen(dt);
        }

        /// <summary>
        /// 播放弹出过渡：把缩放放到「基准 × PanelOpenFrom」，再用弹簧弹回基准。
        /// <para>
        /// 过渡途中重复调用是安全的：直接重置起点重播，不会把两段动画叠在一起，
        /// 也不会因为上一段的回调残留而报错。
        /// </para>
        /// </summary>
        public void PlayOpen()
        {
            if (!_initialized) return;

            // 取消还没落地的关闭回调：这一段关闭已经被撤销，关闭完再触发它就错了。
            _onClosed = null;
            _closing = false;
            _closeElapsed = 0f;

            _spring.Configure(ButtonFeelDefaults.PanelOpenStiffness, ButtonFeelDefaults.PanelOpenDamping);
            _spring.Snap(ButtonFeelDefaults.PanelOpenFrom);
            _spring.Target = BaseFactor;

            _factor = ButtonFeelDefaults.PanelOpenFrom;
            _openElapsed = 0f;

            _isOpen = true;
            _isAnimating = true;

            ApplyScale(_factor);
        }

        /// <summary>
        /// 播放关闭过渡：在 <see cref="ButtonFeelDefaults.PanelCloseDuration"/> 秒内
        /// 把缩放从当前值单调缩到「基准 × <see cref="ButtonFeelDefaults.PanelCloseTo"/>」，
        /// 到位后把面板 SetActive(false)，再触发 onClosed（只触发一次）。
        /// <para>
        /// 面板已经不在场（被外部直接关掉）时直接返回：不播动画、也不触发回调。
        /// </para>
        /// </summary>
        public void PlayClose(System.Action onClosed = null)
        {
            if (!_initialized) return;
            if (_targetRect == null) return;
            if (!_targetRect.gameObject.activeInHierarchy) return;

            // 起始系数夹到 [收尾值, 基准]：
            // 关闭若发生在弹出动画途中，当前系数可能略高于基准（弹簧过冲）或还没弹到基准，
            // 夹一下才能保证关闭段全程不高于基准、不低于收尾值，绝不出现「先放大」。
            float from = Mathf.Clamp(_factor, ButtonFeelDefaults.PanelCloseTo, BaseFactor);

            _closeFrom = from;
            _closeTo = ButtonFeelDefaults.PanelCloseTo;
            _closeElapsed = 0f;
            _closing = true;
            _isAnimating = true;
            _isOpen = false;
            _onClosed = onClosed;

            // 停掉弹出弹簧，关闭段完全由曲线接管，两段动画不会互相拉扯。
            _spring.Snap(from);
            _factor = from;

            ApplyScale(_factor);
        }

        /// <summary>
        /// 立刻把缩放对齐到基准并标记为「已打开」，不播任何动画。
        /// 用于初始化，或者需要跳过过渡的场景（例如关闭动画还没播完，面板又被重新显示）。
        /// </summary>
        public void SnapOpen()
        {
            if (!_initialized) return;

            _onClosed = null;
            _closing = false;
            _closeElapsed = 0f;
            _openElapsed = 0f;

            _spring.Snap(BaseFactor);
            _factor = BaseFactor;

            _isOpen = true;
            _isAnimating = false;

            ApplyScale(_factor);
        }

        /// <summary>
        /// 推进弹出过渡：弹簧步进一次并写回缩放。
        /// <para>
        /// 结束条件是「名义时长走完 + 弹簧已经稳定」，而不是「到点就掐断」：
        /// 弹簧的过冲峰值出现在名义时长之后一点，回落的那一下正是 Q 弹的来源，
        /// 提前停手就看不到回弹了。稳定后把系数对齐到基准，保证随后关闭段的起始值精确是 1.0。
        /// </para>
        /// </summary>
        private void AdvanceOpen(float dt)
        {
            _openElapsed += dt;

            _spring.Step(dt);
            _factor = _spring.Value;
            ApplyScale(_factor);

            bool settled = Mathf.Abs(_factor - _spring.Target) <= SettlePositionTolerance
                && Mathf.Abs(_spring.Velocity) <= SettleVelocityTolerance;

            if (_openElapsed >= ButtonFeelDefaults.PanelOpenDuration && settled)
            {
                FinishOpen();
                return;
            }

            // 兜底：参数被改成不收敛时，也不能让面板永远停在动画态。
            if (_openElapsed >= ButtonFeelDefaults.PanelOpenDuration * OpenTimeoutScale)
            {
                FinishOpen();
            }
        }

        /// <summary>弹出收尾：系数对齐到基准（缩放精确落在 _baseScale），状态归位。</summary>
        private void FinishOpen()
        {
            _factor = BaseFactor;
            _spring.Snap(BaseFactor);
            ApplyScale(_factor);

            _isAnimating = false;
            _closing = false;
            _isOpen = true;
        }

        /// <summary>
        /// 推进关闭过渡：用归一化缓动把系数从起始值单调缩到收尾值。
        /// 用「收尾值 + (起始值 - 收尾值) × (1 - 缓动)」而不是「起始值 × (1 - 缓动) + 收尾值 × 缓动」：
        /// 前者在缓动到 1 时精确落在收尾值上，退化区间（起始值 == 收尾值）也恒等于收尾值、不会有 1ulp 抖动。
        /// </summary>
        private void AdvanceClose(float dt)
        {
            _closeElapsed += dt;

            float duration = ButtonFeelDefaults.PanelCloseDuration;
            if (_closeElapsed >= duration)
            {
                _closeElapsed = duration;
                _factor = _closeTo;
                ApplyScale(_factor);
                FinishClose();
                return;
            }

            float progress = duration > 0f ? Mathf.Clamp01(_closeElapsed / duration) : 1f;
            float eased = ButtonFeelCurves.OutQuad(progress);

            _factor = _closeTo + (_closeFrom - _closeTo) * (1f - eased);
            ApplyScale(_factor);
        }

        /// <summary>
        /// 关闭收尾：先把面板 SetActive(false)，再触发回调（只触发一次）。
        /// 回调先取出来再关面板 —— 关面板会触发 OnDisable，OnDisable 里会把待触发回调清掉。
        /// </summary>
        private void FinishClose()
        {
            _isAnimating = false;
            _closing = false;
            _isOpen = false;

            System.Action callback = _onClosed;
            _onClosed = null;

            if (_targetRect != null) _targetRect.gameObject.SetActive(false);

            if (callback != null) callback.Invoke();
        }

        /// <summary>
        /// 写回缩放：只写 localScale，系数相对基准 _baseScale。
        /// 锚点位置、尺寸、角度一律不碰。
        /// </summary>
        private void ApplyScale(float factor)
        {
            if (_targetRect == null) return;
            _targetRect.localScale = _baseScale * factor;
        }
    }
}
