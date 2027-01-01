namespace RunningGame.UI
{
    /// <summary>
    /// 按钮手感的全部落地常量（只放常量，不含任何逻辑）。
    /// 数值来自用户选定的方案 E′ = A + C + D（剔除 B，动画节奏全部按方案 A），
    /// 这里是全工程唯一一份权威来源：后续组件的序列化字段默认值都从这里取，
    /// 改这里就能整体调手感，不用逐个组件改数字。
    /// </summary>
    public static class ButtonFeelDefaults
    {
        // ---- 待机呼吸（方案 A 的节奏）----
        /// <summary>待机时纵向呼吸的幅度：scaleY 在 1 ± 该值之间缓慢起伏（方案 A）。</summary>
        public const float IdleBreathAmplitude = 0.012f;

        /// <summary>待机呼吸一个完整周期所需的秒数（方案 A）。</summary>
        public const float IdleBreathPeriod = 2.6f;

        // ---- 悬停 / 键盘焦点（方案 A 的弹簧 + 方案 D 的倾斜）----
        /// <summary>悬停或获得焦点时的放大倍数（方案 A）。</summary>
        public const float HoverScale = 1.08f;

        /// <summary>悬停时平面倾斜的角度上限（rotation.z，±3°，取方案 D 幅度的一半，方案 A + D）。</summary>
        public const float HoverTiltDegrees = 3f;

        /// <summary>悬停弹簧的刚度系数 k（方案 A）。</summary>
        public const float HoverStiffness = 220f;

        /// <summary>悬停弹簧的阻尼系数 c（方案 A，ζ≈0.61）。</summary>
        public const float HoverDamping = 18f;

        // ---- 按下瞬间（方案 A 的节奏）----
        /// <summary>从松手到压扁态的到位时长（秒）（方案 A，60 ms）。</summary>
        public const float PressDuration = 0.06f;

        /// <summary>按下瞬间 X 轴的压扁倍率（方案 A）。</summary>
        public const float PressScaleX = 1.10f;

        /// <summary>按下瞬间 Y 轴的压扁倍率（方案 A，体积≈0.95）。</summary>
        public const float PressScaleY = 0.86f;

        // ---- 松开回弹（方案 A 的弹簧，X / Y 错相）----
        /// <summary>松开回弹时 X 轴弹簧的刚度系数 k（方案 A，ζ≈0.41）。</summary>
        public const float ReleaseStiffnessX = 180f;

        /// <summary>松开回弹时 X 轴弹簧的阻尼系数 c（方案 A）。</summary>
        public const float ReleaseDampingX = 11f;

        /// <summary>松开回弹时 Y 轴弹簧的刚度系数 k（方案 A，ζ≈0.35）。</summary>
        public const float ReleaseStiffnessY = 240f;

        /// <summary>松开回弹时 Y 轴弹簧的阻尼系数 c（方案 A）。</summary>
        public const float ReleaseDampingY = 11f;

        // ---- 文字二次跳（方案 C）----
        /// <summary>松手后文字二次跳的延迟（秒）（方案 C，+80 ms）。</summary>
        public const float TextHopDelay = 0.08f;

        /// <summary>文字二次跳的峰值倍率（方案 C，1.10）。</summary>
        public const float TextHopPeak = 1.10f;

        /// <summary>文字二次跳一个来回的时长（秒）（方案 C，140 ms）。</summary>
        public const float TextHopDuration = 0.14f;

        // ---- 禁用态（共用）----
        /// <summary>禁用态恢复时淡回原样的时长（秒）（共用，120 ms）。</summary>
        public const float DisabledRecoverDuration = 0.12f;

        // ---- 面板开合（统一）----
        /// <summary>面板弹入动画的起始缩放（方案 A / 统一，0.92）。</summary>
        public const float PanelOpenFrom = 0.92f;

        /// <summary>面板弹入弹簧的刚度系数 k（方案 A / 统一，ζ≈0.65）。</summary>
        public const float PanelOpenStiffness = 240f;

        /// <summary>面板弹入弹簧的阻尼系数 c（方案 A / 统一）。</summary>
        public const float PanelOpenDamping = 20f;

        /// <summary>面板弹入动画的时长（秒）（方案 A / 统一，220 ms）。</summary>
        public const float PanelOpenDuration = 0.22f;

        /// <summary>面板关闭动画的收尾缩放（统一，0.94）。</summary>
        public const float PanelCloseTo = 0.94f;

        /// <summary>面板关闭动画的时长（秒）（统一，220 ms，与弹出对称）。</summary>
        public const float PanelCloseDuration = 0.22f;

        // ---- 音效 pitch 随机与去重（共用）----
        /// <summary>悬停音随机 pitch 的下界（共用，0.96）。</summary>
        public const float HoverPitchMin = 0.96f;

        /// <summary>悬停音随机 pitch 的上界（共用，1.04）。</summary>
        public const float HoverPitchMax = 1.04f;

        /// <summary>点击音随机 pitch 的下界（共用，0.93）。</summary>
        public const float ClickPitchMin = 0.93f;

        /// <summary>点击音随机 pitch 的上界（共用，1.07）。</summary>
        public const float ClickPitchMax = 1.07f;

        /// <summary>悬停音的去重时间窗（秒）（共用，0.15 s）。</summary>
        public const float HoverDedupeWindow = 0.15f;

        /// <summary>点击音的去重时间窗（秒）（共用，0.05 s）。</summary>
        public const float ClickDedupeWindow = 0.05f;

        // ---- 离场门禁 ----
        /// <summary>
        /// 「点完就离场」的按钮在真正执行离场动作（跳转场景 / 退出 / 关面板）之前要等多久（秒）。
        /// <para>
        /// 这个延时是为了让玩家看见按钮的回弹：文字二次跳一共 80 + 140 = 220 ms，
        /// 松开后的第一次大过冲约 0.24 s，两者叠在一起约 0.26 s；
        /// 0.35 s 可以把它们整段盖住，场景切换 / 退出发生在回弹之后。
        /// 可调区间 0.30–0.45 s：低于 0.30 s 会切掉过冲尾巴，高于 0.45 s 会让"点了没反应"的感觉变明显。
        /// </para>
        /// <para>
        /// 这里只放常量、不放逻辑；延时本身由 ButtonExitGateCore / ButtonExitGate 实现。
        /// </para>
        /// </summary>
        public const float ExitActionDelaySeconds = 0.35f;

        // ---- 弹窗压暗层（Scrim）----
        /// <summary>
        /// 弹窗压暗层的目标透明度：<c>Color(0, 0, 0, 0.55)</c>。
        /// <para>
        /// 数值与场景里本来就正确的那块压暗层（IntroCanvas / Scrim）**完全一致**，
        /// 这样"Clue 提示页"与"暂停 / 设置 / 关卡选择 / 通关结算"用的是同一个浓度，
        /// 全工程看上去是统一的。调浓调浅只改这一个数字。
        /// </para>
        /// </summary>
        public const float ScrimAlpha = 0.55f;

        /// <summary>
        /// 弹窗压暗层的淡入时长（秒，150 ms）。
        /// <para>
        /// 淡入比淡出快：面板弹入本身就是 220 ms 的 Q 弹，
        /// 灰底用 150 ms 柔和地跟上来，既不会抢戏也不会显得"啪"地一下黑掉。
        /// </para>
        /// </summary>
        public const float ScrimFadeInDuration = 0.15f;

        /// <summary>
        /// 弹窗压暗层的淡出时长（秒）。
        /// <para>
        /// **直接引用 <see cref="PanelCloseDuration"/>**，不另写一个魔法数字：
        /// 面板关闭过渡与压暗层淡出必须同时走完，画面上才是"卡片缩下去、灰底跟着化开"，
        /// 而不是"卡片没了、灰底还赖着不走"或反过来。
        /// 改面板关闭时长，这里的淡出时长自动跟着变。
        /// </para>
        /// </summary>
        public const float ScrimFadeOutDuration = PanelCloseDuration;
    }
}
