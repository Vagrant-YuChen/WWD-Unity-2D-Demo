using UnityEngine;

namespace RunningGame.UI
{
    /// <summary>
    /// 按钮粒子反馈的**接口骨架**（方案 C 的可选项）。
    /// <para>
    /// 按用户选定的方案 E′ = A + C + D（approval.md §2.5 第 4 条）：粒子只留开关与接口骨架，
    /// 不实现发射逻辑、不预热对象池、不新增贴图、不主动创建任何对象。
    /// 因此本组件在骨架阶段**不改变任何运行时行为**——开关打开也不会有东西冒出来。
    /// </para>
    /// <para>
    /// 与 <see cref="ButtonFeel"/> / <see cref="ButtonFeelTextHop"/> 的分工：
    /// 本组件只做「订阅阶段变化 → 判断开关与阶段 → 调用发射接口」这一层接线，
    /// 真正发射的实现留给后续任务补齐。
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ButtonFeelParticles : MonoBehaviour
    {
        /// <summary>
        /// 驱动本组件的按钮反馈主组件。
        /// 为空时在 Awake 里用 GetComponentInParent 向父级查找（即把本组件挂在按钮节点上）。
        /// </summary>
        public ButtonFeel feel;

        /// <summary>
        /// 粒子总开关。E′ 决议：默认关闭（false），骨架阶段即使打开也不会发射任何东西。
        /// </summary>
        public bool particlesEnabled = false;

        /// <summary>
        /// 触发发射的阶段（预留接口）。默认在按下时触发，与文字二次跳的触发点一致。
        /// </summary>
        public ButtonFeel.ButtonFeelPhase emitOn = ButtonFeel.ButtonFeelPhase.Press;

        /// <summary>是否已订阅 <see cref="ButtonFeel.PhaseChanged"/>，保证退订不重复也不漏。</summary>
        private bool _subscribed;

        /// <summary>
        /// 初始化：解析按钮反馈主组件。骨架阶段不预热任何资源。
        /// </summary>
        private void Awake()
        {
            if (feel == null) feel = GetComponentInParent<ButtonFeel>();
        }

        /// <summary>
        /// 启用时订阅 <see cref="ButtonFeel.PhaseChanged"/>。
        /// 阶段回调只在阶段真正切换时触发一次，所以订阅一次即可。
        /// </summary>
        private void OnEnable()
        {
            if (feel == null) feel = GetComponentInParent<ButtonFeel>();
            if (feel == null) return;

            if (!_subscribed)
            {
                feel.PhaseChanged += OnFeelPhaseChanged;
                _subscribed = true;
            }
        }

        /// <summary>
        /// 停用时退订。骨架阶段没有任何需要清理的运行时状态。
        /// </summary>
        private void OnDisable()
        {
            if (_subscribed && feel != null)
            {
                feel.PhaseChanged -= OnFeelPhaseChanged;
            }
            _subscribed = false;
        }

        /// <summary>
        /// 阶段回调：开关打开且阶段命中时调用发射接口。
        /// 默认 <see cref="particlesEnabled"/> 为关闭，因此这条链路默认什么都不发生。
        /// </summary>
        /// <param name="phase">刚刚切换到的阶段。</param>
        private void OnFeelPhaseChanged(ButtonFeel.ButtonFeelPhase phase)
        {
            if (!particlesEnabled) return;
            if (phase != emitOn) return;

            Emit();
        }

        /// <summary>
        /// 发射接口（预留）。
        /// <para>
        /// 空实现：按 E′ 决议（approval.md §2.5 第 4 条），粒子默认关闭且不实现发射逻辑、
        /// 不预热对象池、不新增贴图；如需开启请在后续任务中补齐。
        /// </para>
        /// <para>
        /// TODO（后续任务）：在这里接入真正的发射实现，并补上对象池预热与资源加载；
        /// 在那之前本方法必须保持为空，否则会与「不新增贴图、不预热对象池」的决议冲突。
        /// </para>
        /// </summary>
        public void Emit()
        {
            // 空实现：按 E′ 决议，粒子默认关闭且不实现发射逻辑、不预热对象池、不新增贴图；
            // 如需开启请在后续任务中补齐。
        }
    }
}
