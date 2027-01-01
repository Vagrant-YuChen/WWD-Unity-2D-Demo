namespace RunningGame.UI
{
    /// <summary>
    /// 弹窗压暗层（Scrim）的**纯 C# 内核**：把"这一组弹窗要不要压暗背景、压到多浓、
    /// 什么时候开始淡出"做成一个不依赖 UnityEngine、只靠调用方喂时间的可测状态机。
    /// <para>
    /// 为什么单独拆一个内核：
    /// - Unity 壳（<see cref="ModalScrimGroup"/>）要在 Update 里用
    ///   <c>Time.unscaledDeltaTime</c> 推进，因为暂停菜单 / 结算面板都是 timeScale = 0，
    ///   用受缩放影响的时间会永远淡不出去；
    /// - 但 EditMode 单元测试没法推进真实帧。所以核心只认"喂进来的 dt"，
    ///   测试可以直接喂任意步长 = 完全可控的时钟。
    /// </para>
    /// <para>
    /// 核心只回答三件事：当前 alpha 是多少、压暗层该不该处于激活状态、
    /// 压暗层该不该拦截鼠标。
    /// **它完全不认识 GameObject、也不认识面板** —— "组内还有没有面板在场"
    /// 由调用方以一个 bool 喂进来（Unity 壳里就是 <c>panel.activeInHierarchy</c>）。
    /// </para>
    /// <para>
    /// 关键规则（"同组互切不闪"的实现基础）：
    /// 只要组内还有任何一个面板在场（<c>activeInHierarchy == true</c>，
    /// 含正在播 220 ms 关闭过渡的兄弟面板），alpha 就**只升不降**、维持在目标值；
    /// 只有组内最后一个面板真正隐藏之后，压暗层才开始淡出。
    /// 这正是"点 Options 时关掉 Pause"不会看到灰底闪一下的原因：
    /// 关掉的旧面板在过渡期间仍然是激活状态，组内因此始终"有人在场"。
    /// </para>
    /// </summary>
    public sealed class ModalScrimCore
    {
        /// <summary>压暗层的四个阶段。</summary>
        public enum Phase
        {
            /// <summary>完全隐藏：alpha = 0，不激活、不拦鼠标。</summary>
            Hidden = 0,

            /// <summary>正在淡入：alpha 从当前值升向目标值。</summary>
            FadingIn = 1,

            /// <summary>常亮：alpha 稳定在目标值。</summary>
            Visible = 2,

            /// <summary>正在淡出：alpha 从当前值降到 0。</summary>
            FadingOut = 3,
        }

        /// <summary>压暗层的目标透明度（与权威常量一致）。</summary>
        public float TargetAlpha { get; set; }

        /// <summary>淡入时长（秒）。</summary>
        public float FadeInDuration { get; set; }

        /// <summary>淡出时长（秒）。</summary>
        public float FadeOutDuration { get; set; }

        /// <summary>当前压暗浓度（Image 颜色里的 alpha）。</summary>
        public float Alpha { get; private set; }

        /// <summary>压暗层当前是否应该处于激活状态（决定 GameObject 的 activeSelf）。</summary>
        public bool ShouldBeActive { get; private set; }

        /// <summary>压暗层当前是否应该拦截鼠标（决定 Image 的 raycastTarget）。</summary>
        public bool ShouldRaycast { get; private set; }

        /// <summary>当前阶段。</summary>
        public Phase CurrentPhase { get { return _phase; } }

        /// <summary>当前阶段。</summary>
        private Phase _phase;

        /// <summary>本段过渡的起始 alpha。</summary>
        private float _startAlpha;

        /// <summary>本段过渡的归一化进度（0..1）。</summary>
        private float _progress;

        /// <summary>用权威常量构造：目标 0.55、淡入 150 ms、淡出与面板关闭同步。</summary>
        public ModalScrimCore()
            : this(ButtonFeelDefaults.ScrimAlpha,
                   ButtonFeelDefaults.ScrimFadeInDuration,
                   ButtonFeelDefaults.ScrimFadeOutDuration)
        {
        }

        /// <summary>用显式参数构造（测试与调参用）。</summary>
        /// <param name="targetAlpha">目标透明度。</param>
        /// <param name="fadeInDuration">淡入时长（秒）。</param>
        /// <param name="fadeOutDuration">淡出时长（秒）。</param>
        public ModalScrimCore(float targetAlpha, float fadeInDuration, float fadeOutDuration)
        {
            TargetAlpha = targetAlpha;
            FadeInDuration = fadeInDuration;
            FadeOutDuration = fadeOutDuration;
            Reset();
        }

        /// <summary>
        /// 推进一帧。
        /// </summary>
        /// <param name="dt">本帧经过的秒数（调用方喂 unscaled 步长）；非数字或负数视为 0。</param>
        /// <param name="anyPanelVisible">
        /// 组内是否还有面板在场（<c>activeInHierarchy == true</c>，含正在播关闭过渡的兄弟面板）。
        /// </param>
        public void Advance(float dt, bool anyPanelVisible)
        {
            if (float.IsNaN(dt) || dt < 0f) dt = 0f;

            if (anyPanelVisible)
            {
                // 组内还有面板在场：压暗层保持激活，alpha 只升不降。
                if (_phase == Phase.Hidden)
                {
                    _startAlpha = 0f;
                    _progress = 0f;
                    _phase = Phase.FadingIn;
                }
                else if (_phase == Phase.FadingOut)
                {
                    // 淡出途中又有面板打开了：从当前 alpha 平滑地接回淡入，
                    // 不允许出现"先暗下去再突然亮起来"的闪断。
                    _startAlpha = Alpha;
                    _progress = 0f;
                    _phase = Phase.FadingIn;
                }

                if (_phase == Phase.FadingIn)
                {
                    _progress = AdvanceProgress(_progress, dt, FadeInDuration);
                    Alpha = _startAlpha + (TargetAlpha - _startAlpha) * Ease(_progress);
                    if (_progress >= 1f)
                    {
                        Alpha = TargetAlpha;
                        _phase = Phase.Visible;
                    }
                }
                else
                {
                    Alpha = TargetAlpha;
                }

                ShouldBeActive = true;
                ShouldRaycast = true;
                return;
            }

            // 组内已经没有面板在场
            if (_phase == Phase.Hidden)
            {
                Alpha = 0f;
                ShouldBeActive = false;
                ShouldRaycast = false;
                return;
            }

            if (_phase != Phase.FadingOut)
            {
                // 从「淡入中 / 常亮」转入淡出：从当前 alpha 平滑地往下走，
                // 不会因为切换瞬间的 alpha 突变而跳一格。
                _startAlpha = Alpha;
                _progress = 0f;
                _phase = Phase.FadingOut;
            }

            _progress = AdvanceProgress(_progress, dt, FadeOutDuration);
            Alpha = _startAlpha * (1f - Ease(_progress));

            if (_progress >= 1f)
            {
                Alpha = 0f;
                _phase = Phase.Hidden;
                ShouldBeActive = false;
                ShouldRaycast = false;
                return;
            }

            // 淡出期间仍然保持激活并继续拦截鼠标：
            // 灰底还在画面上，就不该让点击穿透到后面的菜单按钮。
            ShouldBeActive = true;
            ShouldRaycast = true;
        }

        /// <summary>
        /// 复位：回到完全隐藏（alpha = 0、不激活、不拦鼠标）。
        /// 场景卸载 / 组件被停用时调用，保证不会留下关不掉的一层半透明黑。
        /// </summary>
        public void Reset()
        {
            _phase = Phase.Hidden;
            _startAlpha = 0f;
            _progress = 0f;
            Alpha = 0f;
            ShouldBeActive = false;
            ShouldRaycast = false;
        }

        /// <summary>推进归一化进度并夹到 0..1。时长为 0 时直接到位。</summary>
        private static float AdvanceProgress(float progress, float dt, float duration)
        {
            if (duration <= 0f) return 1f;
            float p = progress + dt / duration;
            return p > 1f ? 1f : p;
        }

        /// <summary>
        /// 缓动：smoothstep（3t² - 2t³）。
        /// 两头都软，中间快 —— 淡入淡出都不会有生硬的拐点。
        /// </summary>
        private static float Ease(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }
    }
}
