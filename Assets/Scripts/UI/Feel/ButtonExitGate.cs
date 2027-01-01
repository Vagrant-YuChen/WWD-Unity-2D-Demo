using UnityEngine;

namespace RunningGame.UI
{
    /// <summary>
    /// 「离场门禁」的 Unity 壳：把"等一小会儿再执行离场动作"落到运行时帧循环上。
    /// <para>
    /// 存在的理由：UGUI 的 Button 在松手当帧就会触发 onClick，而同一帧
    /// <c>SceneManager.LoadScene</c> / <c>Application.Quit</c> 就把画面换掉了，
    /// 按钮的回弹（松开弹簧 + 文字二次跳）一秒都来不及播。
    /// 本组件在 onClick 与"离场动作"之间插一段固定延时，让回弹先播完。
    /// </para>
    /// <para>
    /// 重要边界：
    /// - **只延迟离场业务动作**。按下压扁、松开回弹、文字二次跳、点击音都在松手瞬间照常发生
    ///   （那些由 ButtonFeel / ButtonFeelTextHop / UiButtonSfx 负责，本组件完全不碰）。
    /// - **不做防重入的副作用**。绝不用 <c>interactable = false</c> / <c>SetActive(false)</c> /
    ///   停用组件来挡重复点击 —— 那会触发 ButtonFeel 的禁用态复位，把回弹直接吞掉。
    ///   这里只用一个一次性的 pending 标志。
    /// </para>
    /// <para>
    /// 生命周期：常驻（DontDestroyOnLoad），保证延时期间与动作执行的那一刻它还活着 ——
    /// 离场动作本身就是换场景 / 退出，如果门禁挂在会被卸载的场景对象上，
    /// 延时还没走完就被一起卸载了，动作就永远不会执行。
    /// </para>
    /// <para>
    /// 计时使用 <c>Time.unscaledDeltaTime</c>：暂停菜单 / 开场弹窗 / 结算面板都是 timeScale = 0，
    /// 用受缩放影响的时间会永远等不到 0.35 s。
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ButtonExitGate : MonoBehaviour
    {
        /// <summary>全局唯一的门禁实例（常驻，不随场景卸载）。</summary>
        private static ButtonExitGate _instance;

        /// <summary>纯 C# 状态机：真正的计时与防重入逻辑都在它里面。</summary>
        private readonly ButtonExitGateCore _core = new ButtonExitGateCore();

        /// <summary>当前待执行动作的发起者（发起动作的控制器）。</summary>
        private UnityEngine.Object _owner;

        /// <summary>当前待执行的离场动作。</summary>
        private System.Action _action;

        /// <summary>
        /// 全局是否正处在离场延时等待期。
        /// <para>
        /// 等待期间各控制器用它来忽略自己的其它按钮回调与快捷键，
        /// 避免"点了 Start 正在等，又点开设置面板，0.2 s 后场景还是被切走"的交错状态。
        /// </para>
        /// </summary>
        public static bool IsPending
        {
            get { return _instance != null && _instance._core.IsPending; }
        }

        /// <summary>场景加载完成后自动建立常驻门禁（工程里没有手写的常驻对象可用）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInstance();
        }

        /// <summary>
        /// 取门禁实例，没有就建一个常驻的。
        /// </summary>
        /// <returns>门禁实例；建不出来时返回 null。</returns>
        private static ButtonExitGate EnsureInstance()
        {
            if (_instance != null) return _instance;

            var go = new GameObject("ButtonExitGate");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ButtonExitGate>();
            return _instance;
        }

        /// <summary>
        /// 静态入口：请求在 <see cref="ButtonFeelDefaults.ExitActionDelaySeconds"/> 秒之后
        /// 执行一个离场动作（换场景 / 退出 / 关面板）。
        /// <para>
        /// 等待期间的任何新请求一律被忽略（返回 false），不会排队、不会执行第二次。
        /// </para>
        /// </summary>
        /// <param name="owner">发起动作的控制器；执行前会检查它是否还活着。</param>
        /// <param name="action">延时结束后要执行的离场动作。</param>
        /// <returns>请求被受理返回 true；等待期中的重复请求返回 false。</returns>
        public static bool Run(UnityEngine.Object owner, System.Action action)
        {
            if (action == null) return false;

            var gate = EnsureInstance();
            if (gate == null) return false;

            if (!gate._core.TryBegin()) return false;

            gate._owner = owner;
            gate._action = action;
            return true;
        }

        /// <summary>
        /// 非离场按钮的入口：等待期间一律忽略；否则**立即**执行，不加任何延时。
        /// <para>
        /// 给"点完还留在原地"的按钮用（例如主菜单的 Options / LevelSelect）：
        /// 它们不需要等回弹，但同样不能在别的离场动作等待期间被点开，
        /// 否则会出现"正在等场景切换，弹窗却又被打开了"的交错状态。
        /// </para>
        /// </summary>
        /// <param name="action">要立即执行的动作。</param>
        /// <returns>执行了返回 true；等待期间被忽略返回 false。</returns>
        public static bool RunImmediate(System.Action action)
        {
            if (action == null) return false;
            if (IsPending) return false;

            action();
            return true;
        }

        /// <summary>
        /// 每帧推进等待计时：用 unscaled 时间，timeScale = 0 的面板里同样走完。
        /// </summary>
        private void Update()
        {
            if (!_core.IsPending) return;
            if (!_core.Advance(Time.unscaledDeltaTime)) return;

            // 到点：先把待执行的东西取出来并清空，避免动作执行期间又冒出悬挂委托。
            var action = _action;
            var owner = _owner;
            _action = null;
            _owner = null;

            // 执行前必须确认 owner 还活着：Unity 的 == null 重载会把"已销毁"也判成 null。
            // owner 已销毁（期间换了场景）就放弃动作，绝不去调用一个失效委托，更不许抛异常。
            if (owner != null && action != null)
            {
                action();
            }

            _core.Reset();
        }

        /// <summary>
        /// 被停用时安全清理：丢掉待执行动作与计时，绝不留悬挂委托。
        /// </summary>
        private void OnDisable()
        {
            ClearPending();
        }

        /// <summary>
        /// 销毁时安全清理，并释放全局引用。
        /// </summary>
        private void OnDestroy()
        {
            ClearPending();
            if (_instance == this) _instance = null;
        }

        /// <summary>清掉待执行动作与等待标志，不执行任何动作。</summary>
        private void ClearPending()
        {
            _action = null;
            _owner = null;
            _core.Reset();
        }
    }
}
