using UnityEngine;

namespace RunningGame.UI
{
    /// <summary>
    /// 单自由度阻尼弹簧（值类型，无副作用、可脱离界面单独做数值验证）。
    /// 这是按钮手感方案的数学内核：缩放、倾斜、面板开合都靠它把"当前值"拉向"目标值"。
    /// 设计约定：
    /// - 用 struct 而不是 class，避免每个按钮多一次堆分配；
    /// - 时间由调用方传入，本模块不依赖任何时间系统，暂停时也能照常推进；
    /// - 每帧步长先夹到 1/30 秒，防止掉帧或断点导致的数值发散。
    /// </summary>
    public struct ButtonFeelSpring
    {
        /// <summary>当前值（例如缩放的 x 分量）。</summary>
        public float Value;

        /// <summary>当前速度，单位为「单位/秒」，由弹簧积分产生。</summary>
        public float Velocity;

        /// <summary>目标值，弹簧最终会收敛到这里。</summary>
        public float Target;

        /// <summary>刚度系数 k：越大回弹越硬、到得越快。</summary>
        public float Stiffness;

        /// <summary>阻尼系数 c：越大过冲越少、收敛越稳。</summary>
        public float Damping;

        /// <summary>
        /// 只设置刚度 k 与阻尼 c，不动当前的 Value / Velocity / Target。
        /// 用于在同一个弹簧上切换不同阶段的参数（例如按下用一组、松开用另一组）。
        /// </summary>
        /// <param name="stiffness">刚度系数 k。</param>
        /// <param name="damping">阻尼系数 c。</param>
        public void Configure(float stiffness, float damping)
        {
            Stiffness = stiffness;
            Damping = damping;
        }

        /// <summary>
        /// 瞬间把当前值对齐到指定值：Value 与 Target 同时置为该值，速度清零。
        /// 用于初始化或硬复位（例如对象被重新启用时）。
        /// </summary>
        /// <param name="value">要对齐到的目标值。</param>
        public void Snap(float value)
        {
            Value = value;
            Target = value;
            Velocity = 0f;
        }

        /// <summary>
        /// 推进一帧。内部先把步长夹到 1/30 秒，再用半隐式欧拉积分更新速度与当前值。
        /// </summary>
        /// <param name="dt">本帧经过的秒数；小于等于 0 视为不推进，大于 1/30 秒按 1/30 秒处理。</param>
        public void Step(float dt)
        {
            dt = ClampDt(dt);
            Velocity += (-Stiffness * (Value - Target) - Damping * Velocity) * dt;
            Value += Velocity * dt;
        }

        /// <summary>
        /// 判断弹簧是否已经稳定：当前值与目标的差、当前速度都在容差之内。
        /// </summary>
        /// <param name="tolerance">允许的误差（同时作用于位置偏差与速度）。</param>
        /// <returns>已稳定返回 true，否则返回 false。</returns>
        public bool IsSettled(float tolerance)
        {
            return Mathf.Abs(Value - Target) <= tolerance && Mathf.Abs(Velocity) <= tolerance;
        }

        /// <summary>
        /// 夹紧单帧步长：返回 Mathf.Clamp(dt, 0f, 1f/30f)。
        /// 非数字（NaN）输入一律归零，避免污染出 NaN 状态。
        /// </summary>
        /// <param name="dt">原始步长（秒）。</param>
        /// <returns>落在 [0, 1/30] 秒区间内的安全步长。</returns>
        public static float ClampDt(float dt)
        {
            if (float.IsNaN(dt)) return 0f;
            return Mathf.Clamp(dt, 0f, 1f / 30f);
        }
    }
}
