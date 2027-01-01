namespace RunningGame.UI
{
    /// <summary>
    /// 「离场门禁」的纯 C# 内核：把"等一小会儿再执行离场动作"这件事做成一个
    /// 不依赖 UnityEngine、只靠调用方喂时间的可测状态机。
    /// <para>
    /// 为什么单独拆一个内核：
    /// - <see cref="ButtonExitGate"/>（Unity 壳）要在 Update 里用
    ///   <c>Time.unscaledDeltaTime</c> 推进，因为暂停菜单 / 开场弹窗 / 结算面板都是
    ///   timeScale = 0，用受缩放影响的时间会永远等不到；
    /// - 但 EditMode 单元测试没法推进真实帧，也不该依赖时间缩放。
    ///   所以核心只认"喂进来的 dt"，测试可以直接喂任意步长 = 完全可控的时钟。
    /// </para>
    /// <para>
    /// 固定延时，而不是"等弹簧收敛"：
    /// ① 最可预测，测试只要喂确定的时间就能确定结果；
    /// ② 不依赖 ButtonFeel 的内部状态，彻底避开"鼠标还停在按钮上时 Phase 是 Hover 而不是 Release"
    ///    这种会把回弹误判成没播完的坑；
    /// ③ 没有 ButtonFeel 的按钮（没有挂手感组件）行为完全一致，不会退化成"立即执行"或抛异常。
    /// </para>
    /// <para>
    /// 状态机很简单：
    /// <list type="bullet">
    /// <item><description>空闲 → <see cref="TryBegin"/> → 等待中（pending）</description></item>
    /// <item><description>等待中 → <see cref="Advance"/> 累计时间到点 → 返回一次 true（"该执行动作了"）</description></item>
    /// <item><description>等待中 → <see cref="TryBegin"/> → 直接返回 false（新请求被忽略，防重入）</description></item>
    /// <item><description>动作执行完 → <see cref="Reset"/> → 回到空闲，可以再次使用</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// 注意：到点之后 pending 标志**不会**自动清掉，必须由执行方显式调用 <see cref="Reset"/>。
    /// 这样"动作正在执行的那一瞬间"仍然是 pending 状态，动作内部再触发新请求也会被挡掉。
    /// </para>
    /// </summary>
    public sealed class ButtonExitGateCore
    {
        /// <summary>本次延时门禁的总时长（秒），取自唯一的权威常量类。</summary>
        public float DelaySeconds { get { return ButtonFeelDefaults.ExitActionDelaySeconds; } }

        /// <summary>已累计的等待时间（秒）。</summary>
        private float _elapsed;

        /// <summary>是否正处在等待期（已经受理了请求、动作还没执行完）。</summary>
        private bool _pending;

        /// <summary>延时是否已经到点过（保证 <see cref="Advance"/> 只返回一次 true）。</summary>
        private bool _fired;

        /// <summary>当前是否处在等待期：已受理请求但动作还没执行。</summary>
        public bool IsPending { get { return _pending; } }

        /// <summary>
        /// 受理一次离场请求，开始计时。
        /// <para>
        /// 防重入：已经在等待期时直接返回 false，**不会**排队、也不会重置计时，
        /// 因此"等待期间又点了别的按钮"只会让那一次点击被忽略，不会产生第二次动作。
        /// </para>
        /// </summary>
        /// <returns>受理成功返回 true；等待期中的重复请求返回 false。</returns>
        public bool TryBegin()
        {
            if (_pending) return false;

            _pending = true;
            _fired = false;
            _elapsed = 0f;
            return true;
        }

        /// <summary>
        /// 推进等待计时。
        /// <para>
        /// 时间由调用方传入（Unity 壳传 <c>Time.unscaledDeltaTime</c>，测试传任意步长），
        /// 所以本模块在 timeScale = 0 的场景下同样照常计时。
        /// </para>
        /// </summary>
        /// <param name="unscaledDt">本帧经过的秒数；小于等于 0 或非数字视为不推进。</param>
        /// <returns>延时到点、应当执行动作时返回 true；**整个等待期只返回一次 true**。</returns>
        public bool Advance(float unscaledDt)
        {
            if (!_pending) return false;
            if (_fired) return false;

            if (!float.IsNaN(unscaledDt) && unscaledDt > 0f) _elapsed += unscaledDt;

            if (_elapsed < DelaySeconds) return false;

            _fired = true;
            return true;
        }

        /// <summary>
        /// 复位：清掉等待标志与计时，回到空闲状态，可以再次 <see cref="TryBegin"/>。
        /// 动作执行完（或被放弃）之后必须调用一次。
        /// </summary>
        public void Reset()
        {
            _pending = false;
            _fired = false;
            _elapsed = 0f;
        }
    }
}
