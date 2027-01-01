using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RunningGame.UI
{
    /// <summary>
    /// 按钮反馈主组件：纯表现层的缩放 / 平面倾斜状态机（方案 E′ = A + C + D）。
    /// <para>
    /// 负责待机呼吸、悬停放大与歪头、按下压扁、松开回弹、禁用态复位这五段表现；
    /// 只写 localScale 与 localEulerAngles.z，不碰锚点位置与尺寸，
    /// 也不碰颜色、材质、音效与文字（那些分别属于后续任务）。
    /// </para>
    /// <para>
    /// 全部时间使用 Time.unscaledDeltaTime：工程里 Panel_Pause / Panel_Options /
    /// Panel_Intro / ResultPanel 四个面板处于 timeScale = 0，
    /// 若用缩放时间，这些面板里的按钮手感会完全静止。
    /// </para>
    /// <para>
    /// 所有手感数字一律取自 <see cref="ButtonFeelDefaults"/>（approval.md §2.3 是唯一权威），
    /// 本组件内不出现任何调参字面量；改手感只需改那一个常量类。
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ButtonFeel : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler,
        ISelectHandler, IDeselectHandler,
        IPointerMoveHandler
    {
        /// <summary>
        /// 按钮反馈的阶段。阶段真正切换时才会触发 <see cref="PhaseChanged"/>。
        /// </summary>
        public enum ButtonFeelPhase
        {
            /// <summary>待机：纵向呼吸，缩放停在基准附近。</summary>
            Idle,

            /// <summary>悬停或键盘焦点：放大到基准的一倍，并跟随鼠标轻微歪头。</summary>
            Hover,

            /// <summary>按下：压扁态（X 略涨、Y 明显压扁），倾斜回正。</summary>
            Press,

            /// <summary>松开：弹簧自然回弹中。</summary>
            Release,

            /// <summary>禁用态：缩放回基准、停止呼吸、倾斜回正。</summary>
            Disabled
        }

        /// <summary>当前所处的反馈阶段。</summary>
        public ButtonFeelPhase Phase { get { return _phase; } }

        /// <summary>
        /// 阶段真正切换时触发一次（仅切换瞬间，不逐帧触发）。
        /// 文字二次跳、粒子接口等后续表现层订阅这个回调来决定何时起跳。
        /// </summary>
        public event System.Action<ButtonFeelPhase> PhaseChanged;

        [Header("目标")]
        /// <summary>
        /// 缩放与倾斜的施加对象；为空时使用本组件所在 GameObject 的 RectTransform。
        /// 只写它的 localScale 与 localEulerAngles.z。
        /// </summary>
        public RectTransform target;

        [Header("开关")]
        /// <summary>
        /// 待机呼吸（纵向 1 ± 1.2%，周期 2.6 s）。E′ 默认开启，可在 Inspector 里关掉。
        /// </summary>
        public bool idleBreathEnabled = true;

        /// <summary>
        /// 悬停时的平面倾斜（跟随鼠标在按钮内的水平偏移，方案 D）。
        /// 关闭后倾斜目标恒为 0，缩放手感不受影响。
        /// </summary>
        public bool tiltEnabled = true;

        /// <summary>
        /// 是否跟随 Selectable.interactable 自动进出禁用态。
        /// 关闭后本组件不读取 interactable，也不会自行进入禁用态。
        /// </summary>
        public bool followInteractable = true;

        [Header("运行时只读")]
        /// <summary>基准缩放：Awake 捕获（或由 <see cref="RecaptureBase"/> 重新捕获）。</summary>
        [SerializeField] private Vector3 _baseScale;

        /// <summary>基准旋转：Awake 捕获（或由 <see cref="RecaptureBase"/> 重新捕获）。</summary>
        [SerializeField] private Vector3 _baseEuler;

        /// <summary>弹簧稳定判定容差（同时作用于位置偏差与速度）。</summary>
        private const float SettleTolerance = 0.001f;

        /// <summary>目标 RectTransform（解析结果，Awake 缓存，避免每帧取组件）。</summary>
        private RectTransform _targetRect;

        /// <summary>可选的 Selectable：禁用态的判定来源。</summary>
        private Selectable _selectable;

        /// <summary>所在 Canvas 的相机（Overlay 画布为 null），用于屏幕点转本地点。</summary>
        private Camera _canvasCamera;

        /// <summary>缩放 X 轴弹簧。</summary>
        private ButtonFeelSpring _springX;

        /// <summary>缩放 Y 轴弹簧。</summary>
        private ButtonFeelSpring _springY;

        /// <summary>倾斜（Z 轴）弹簧，单位为度。</summary>
        private ButtonFeelSpring _springTilt;

        /// <summary>当前阶段。</summary>
        private ButtonFeelPhase _phase = ButtonFeelPhase.Idle;

        /// <summary>是否已完成初始化（Awake 成功解析出目标后为真）。</summary>
        private bool _initialized;

        /// <summary>指针是否停在按钮上。</summary>
        private bool _hovered;

        /// <summary>是否拥有键盘 / 指针焦点。</summary>
        private bool _focused;

        /// <summary>指针是否正按下。</summary>
        private bool _pressed;

        /// <summary>是否处于禁用态。</summary>
        private bool _disabled;

        /// <summary>是否正在从禁用态恢复（恢复淡回期间仍算禁用态）。</summary>
        private bool _recovering;

        /// <summary>待机呼吸的累加时间（unscaled 秒），不用受 timeScale 影响的全局时间，以免暂停时停摆。</summary>
        private float _breathTime;

        /// <summary>倾斜目标角度（度），由鼠标在按钮内的水平偏移换算而来。</summary>
        private float _tiltTarget;

        /// <summary>是否正处于过渡期（按下压扁 / 禁用态淡入淡出），过渡期不走弹簧。</summary>
        private bool _transitionActive;

        /// <summary>是否需要强制写一次 Transform（过渡收尾那一帧必须把最终值落盘）。</summary>
        private bool _forceWrite;

        /// <summary>当前过渡是否为按下压扁过渡（真）或禁用态淡入淡出（假）。</summary>
        private bool _transitionPress;

        /// <summary>当前过渡是否为禁用态恢复淡回。</summary>
        private bool _transitionRecover;

        /// <summary>过渡已进行的时间（秒）。</summary>
        private float _transitionElapsed;

        /// <summary>过渡总时长（秒）。</summary>
        private float _transitionDuration;

        /// <summary>过渡起始缩放。</summary>
        private Vector3 _transitionFrom;

        /// <summary>过渡目标缩放。</summary>
        private Vector3 _transitionTo;

        /// <summary>
        /// 初始化：解析目标、捕获基准、三个弹簧对齐基准。
        /// 这里不订阅任何点击回调（点击业务逻辑不归本组件管），也不做任何逐帧分配。
        /// </summary>
        private void Awake()
        {
            if (target == null) target = GetComponent<RectTransform>();
            _targetRect = target;
            if (_targetRect == null) return;

            _baseScale = _targetRect.localScale;
            _baseEuler = _targetRect.localEulerAngles;

            _springX.Snap(_baseScale.x);
            _springY.Snap(_baseScale.y);
            _springTilt.Snap(0f);

            _selectable = GetComponent<Selectable>();

            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                _canvasCamera = canvas.worldCamera;
            }

            _initialized = true;
        }

        /// <summary>
        /// 关闭时把目标复位到基准：缩放与旋转回到基准、三个弹簧归位、阶段回到待机。
        /// 避免对象被隐藏时停在半路（例如在放大到一半时被 SetActive(false)）。
        /// </summary>
        private void OnDisable()
        {
            if (!_initialized) return;

            if (_targetRect != null)
            {
                _targetRect.localScale = _baseScale;
                _targetRect.localEulerAngles = _baseEuler;
            }

            _springX.Snap(_baseScale.x);
            _springY.Snap(_baseScale.y);
            _springTilt.Snap(0f);

            _hovered = false;
            _focused = false;
            _pressed = false;
            _disabled = false;
            _recovering = false;
            _transitionActive = false;
            _tiltTarget = 0f;

            SetPhase(ButtonFeelPhase.Idle);
        }

        /// <summary>
        /// 每帧推进：禁用态判定 → 过渡或弹簧步进 → 阶段结算 → 有东西在动时才写 Transform。
        /// </summary>
        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            _breathTime += dt;

            UpdateDisabledState();

            if (_transitionActive)
            {
                AdvanceTransition(dt);
            }
            else
            {
                _springX.Step(dt);
                _springY.Step(dt);
            }

            _springTilt.Step(dt);

            ResolvePhase();
            ApplyTransform();
        }

        /// <summary>
        /// 重新捕获基准缩放与基准旋转，并把三个弹簧归位到新基准。
        /// 用于克隆体生成后、或外部动画（例如面板入场动画）结束后重新对齐基准。
        /// 注意：调用时当前缩放应当已经是期望的基准值，否则会把当前形变一并当成新基准。
        /// </summary>
        public void RecaptureBase()
        {
            if (!_initialized) return;

            _baseScale = _targetRect.localScale;
            _baseEuler = _targetRect.localEulerAngles;

            _springX.Snap(_baseScale.x);
            _springY.Snap(_baseScale.y);
            _springTilt.Snap(0f);

            _transitionActive = false;
            _pressed = false;

            if (_hovered || _focused) ApplyHoverState();
            else ApplyReleaseState();

            ResolvePhase();
        }

        /// <summary>指针进入：记录悬停、换算倾斜目标、缩放切到悬停参数。</summary>
        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            UpdateTiltTarget(eventData);

            if (!_pressed && !_disabled) ApplyHoverState();

            ResolvePhase();
        }

        /// <summary>
        /// 指针移出：倾斜目标回 0、缩放切回松开参数。
        /// 按住期间收到移出仍保持按下视觉，直到松开（approval.md §2.5 第 5 条）。
        /// </summary>
        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            _tiltTarget = 0f;

            if (!_pressed && !_disabled) ApplyReleaseState();

            ResolvePhase();
        }

        /// <summary>指针按下：进入压扁过渡（不用弹簧，固定时长到位、不许过冲）。</summary>
        public void OnPointerDown(PointerEventData eventData)
        {
            if (_disabled) return;

            _pressed = true;
            StartPressTransition();

            ResolvePhase();
        }

        /// <summary>指针松开：两个弹簧切到松开参数，目标回基准（仍悬停则回悬停缩放）。</summary>
        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_pressed) return;

            _pressed = false;
            _transitionActive = false;

            ApplyReleaseState();

            ResolvePhase();
        }

        /// <summary>获得焦点（键盘导航或指针点选）：缩放切到悬停参数。</summary>
        public void OnSelect(BaseEventData eventData)
        {
            _focused = true;

            if (!_pressed && !_disabled) ApplyHoverState();

            ResolvePhase();
        }

        /// <summary>失去焦点：缩放切回松开参数。</summary>
        public void OnDeselect(BaseEventData eventData)
        {
            _focused = false;

            if (!_pressed && !_disabled) ApplyReleaseState();

            ResolvePhase();
        }

        /// <summary>
        /// 指针在按钮内移动：刷新倾斜目标，让歪头跟随鼠标水平偏移（方案 D）。
        /// 这是让「倾斜跟随鼠标」真正连续的关键——只有进入 / 离开事件时，
        /// 拿到的位置只是那一刻的快照，歪头会卡在入场位置不动。
        /// </summary>
        public void OnPointerMove(PointerEventData eventData)
        {
            if (_pressed || _disabled) return;

            UpdateTiltTarget(eventData);
            _springTilt.Target = _tiltTarget;
        }

        /// <summary>悬停 / 焦点状态：缩放弹簧切到悬停参数，目标为基准的一倍。</summary>
        private void ApplyHoverState()
        {
            _springX.Configure(ButtonFeelDefaults.HoverStiffness, ButtonFeelDefaults.HoverDamping);
            _springY.Configure(ButtonFeelDefaults.HoverStiffness, ButtonFeelDefaults.HoverDamping);
            _springTilt.Configure(ButtonFeelDefaults.HoverStiffness, ButtonFeelDefaults.HoverDamping);

            Vector3 hover = _baseScale * ButtonFeelDefaults.HoverScale;
            _springX.Target = hover.x;
            _springY.Target = hover.y;
            _springTilt.Target = _tiltTarget;
        }

        /// <summary>松开 / 离开状态：缩放弹簧切到松开参数（X、Y 错相），目标回基准。</summary>
        private void ApplyReleaseState()
        {
            _springX.Configure(ButtonFeelDefaults.ReleaseStiffnessX, ButtonFeelDefaults.ReleaseDampingX);
            _springY.Configure(ButtonFeelDefaults.ReleaseStiffnessY, ButtonFeelDefaults.ReleaseDampingY);
            _springTilt.Configure(ButtonFeelDefaults.HoverStiffness, ButtonFeelDefaults.HoverDamping);

            Vector3 dest = (_hovered || _focused) ? _baseScale * ButtonFeelDefaults.HoverScale : _baseScale;
            _springX.Target = dest.x;
            _springY.Target = dest.y;
            _springTilt.Target = _tiltTarget;
        }

        /// <summary>按下：启动固定时长的压扁过渡，同时把倾斜目标拉回 0。</summary>
        private void StartPressTransition()
        {
            _transitionPress = true;
            _transitionRecover = false;
            _transitionDuration = ButtonFeelDefaults.PressDuration;
            _transitionElapsed = 0f;

            Vector3 from = _targetRect.localScale;
            from.x = _springX.Value;
            from.y = _springY.Value;
            from.z = _baseScale.z;
            _transitionFrom = from;

            Vector3 to = _baseScale * ButtonFeelDefaults.PressScaleX;
            to.y = _baseScale.y * ButtonFeelDefaults.PressScaleY;
            to.z = _baseScale.z;
            _transitionTo = to;

            _springX.Target = to.x;
            _springY.Target = to.y;
            _springTilt.Target = 0f;

            _transitionActive = true;
        }

        /// <summary>
        /// 推进过渡期：按归一化缓动把缩放从起始值插值到目标值。
        /// 进度到 1 时直接写入目标值，保证落位精确等于压扁态（X 1.10、Y 0.86）。
        /// </summary>
        private void AdvanceTransition(float dt)
        {
            _transitionElapsed += dt;

            float progress = _transitionDuration > 0f ? Mathf.Clamp01(_transitionElapsed / _transitionDuration) : 1f;
            float eased = _transitionPress ? ButtonFeelCurves.OutQuad(progress) : ButtonFeelCurves.Linear(progress);

            float x = Mathf.LerpUnclamped(_transitionFrom.x, _transitionTo.x, eased);
            float y = Mathf.LerpUnclamped(_transitionFrom.y, _transitionTo.y, eased);

            if (progress >= 1f)
            {
                x = _transitionTo.x;
                y = _transitionTo.y;
                _transitionActive = false;
                _forceWrite = true;

                if (_transitionRecover)
                {
                    _disabled = false;
                    _recovering = false;

                    if (_hovered || _focused) ApplyHoverState();
                    else ApplyReleaseState();
                }
            }

            _springX.Value = x;
            _springX.Velocity = 0f;
            _springY.Value = y;
            _springY.Velocity = 0f;
        }

        /// <summary>
        /// 禁用态判定：跟随 Selectable.interactable 进 / 出禁用态。
        /// 进入时缩放淡回基准、停止呼吸、倾斜回 0；恢复时按固定时长淡回原样。
        /// </summary>
        private void UpdateDisabledState()
        {
            if (!followInteractable || _selectable == null) return;

            bool usable = _selectable.interactable;

            if (usable)
            {
                if (_disabled && !_recovering) StartRecoverTransition();
            }
            else
            {
                if (!_disabled || _recovering) StartDisableTransition();
            }
        }

        /// <summary>进入禁用态：缩放淡回基准、倾斜回 0、停止呼吸。</summary>
        private void StartDisableTransition()
        {
            _disabled = true;
            _recovering = false;
            _pressed = false;

            _transitionPress = false;
            _transitionRecover = false;
            _transitionDuration = ButtonFeelDefaults.DisabledRecoverDuration;
            _transitionElapsed = 0f;

            Vector3 from = _targetRect.localScale;
            from.x = _springX.Value;
            from.y = _springY.Value;
            from.z = _baseScale.z;
            _transitionFrom = from;

            _transitionTo = _baseScale;

            _springX.Target = _baseScale.x;
            _springY.Target = _baseScale.y;
            _springTilt.Target = 0f;

            _transitionActive = true;
        }

        /// <summary>从禁用态恢复：按固定时长淡回原样（仍悬停 / 有焦点则淡回悬停缩放）。</summary>
        private void StartRecoverTransition()
        {
            _recovering = true;

            _transitionPress = false;
            _transitionRecover = true;
            _transitionDuration = ButtonFeelDefaults.DisabledRecoverDuration;
            _transitionElapsed = 0f;

            Vector3 from = _targetRect.localScale;
            from.x = _springX.Value;
            from.y = _springY.Value;
            from.z = _baseScale.z;
            _transitionFrom = from;

            Vector3 dest = (_hovered || _focused) ? _baseScale * ButtonFeelDefaults.HoverScale : _baseScale;
            _transitionTo = dest;

            _springX.Target = dest.x;
            _springY.Target = dest.y;

            _transitionActive = true;
        }

        /// <summary>
        /// 用鼠标在按钮内的水平偏移换算倾斜目标：
        /// 偏移量先归一化到 −1..1，再乘以倾斜幅度，最后硬夹在 ±幅度之内，绝不超过。
        /// </summary>
        private void UpdateTiltTarget(PointerEventData eventData)
        {
            if (!tiltEnabled)
            {
                _tiltTarget = 0f;
                return;
            }

            Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : _canvasCamera;

            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_targetRect, eventData.position, cam, out local);

            Rect rect = _targetRect.rect;
            float halfWidth = rect.width * 0.5f;
            float offset = 0f;
            if (halfWidth > 0f)
            {
                offset = Mathf.Clamp((local.x - rect.center.x) / halfWidth, -1f, 1f);
            }

            float limit = ButtonFeelDefaults.HoverTiltDegrees;
            _tiltTarget = Mathf.Clamp(offset * limit, -limit, limit);
        }

        /// <summary>
        /// 阶段结算：禁用 &gt; 按下 &gt; 悬停 / 焦点 &gt; 松开回弹中 &gt; 待机。
        /// 只有阶段真正变化时才触发回调。
        /// </summary>
        private void ResolvePhase()
        {
            ButtonFeelPhase next;
            if (_disabled) next = ButtonFeelPhase.Disabled;
            else if (_pressed) next = ButtonFeelPhase.Press;
            else if (_hovered || _focused) next = ButtonFeelPhase.Hover;
            else if (_springX.IsSettled(SettleTolerance)
                && _springY.IsSettled(SettleTolerance)
                && _springTilt.IsSettled(SettleTolerance)) next = ButtonFeelPhase.Idle;
            else next = ButtonFeelPhase.Release;

            SetPhase(next);
        }

        /// <summary>设置阶段并在真正切换时触发回调。</summary>
        private void SetPhase(ButtonFeelPhase next)
        {
            if (_phase == next) return;

            _phase = next;
            PhaseChanged?.Invoke(next);
        }

        /// <summary>
        /// 写 Transform：只有确实有东西在动时才写，避免无谓的 Transform 变更。
        /// 只动 localScale 与 localEulerAngles.z，绝不碰锚点位置与尺寸。
        /// </summary>
        private void ApplyTransform()
        {
            if (_targetRect == null) return;

            bool breathing = idleBreathEnabled && _phase == ButtonFeelPhase.Idle;
            bool moving = _transitionActive || _forceWrite
                || !_springX.IsSettled(SettleTolerance)
                || !_springY.IsSettled(SettleTolerance)
                || !_springTilt.IsSettled(SettleTolerance);

            if (!moving && !breathing) return;

            // 过渡收尾这一帧必须把最终值落盘，否则压扁态的落位值会停在倒数第二帧。
            _forceWrite = false;

            float scaleY = _springY.Value;
            if (breathing)
            {
                scaleY *= 1f + ButtonFeelDefaults.IdleBreathAmplitude
                    * Mathf.Sin(Mathf.PI * 2f * _breathTime / ButtonFeelDefaults.IdleBreathPeriod);
            }

            float limit = ButtonFeelDefaults.HoverTiltDegrees;
            float tilt = Mathf.Clamp(_springTilt.Value, -limit, limit);

            Vector3 scale = _targetRect.localScale;
            scale.x = _springX.Value;
            scale.y = scaleY;
            scale.z = _baseScale.z;
            _targetRect.localScale = scale;

            Vector3 euler = _targetRect.localEulerAngles;
            euler.x = _baseEuler.x;
            euler.y = _baseEuler.y;
            euler.z = _baseEuler.z + tilt;
            _targetRect.localEulerAngles = euler;
        }
    }
}
