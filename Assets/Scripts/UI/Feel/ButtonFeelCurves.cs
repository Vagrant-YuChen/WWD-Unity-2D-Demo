using UnityEngine;

namespace RunningGame.UI
{
    /// <summary>
    /// 按钮手感的归一化缓动曲线集合（纯静态函数，输入输出都是 float）。
    /// 所有曲线都把入参 t 视为已归一化的 0..1 进度，内部先夹紧，
    /// 因此 t 越界时返回端点值而不是发散。零 GC，可脱离界面单独验证。
    /// </summary>
    public static class ButtonFeelCurves
    {
        /// <summary>单帧允许的最大步长（秒），与弹簧内核的步长夹紧保持一致。</summary>
        public const float MaxDeltaTime = 1f / 30f;

        /// <summary>
        /// 把进度夹到 0..1。
        /// </summary>
        /// <param name="t">归一化进度。</param>
        /// <returns>落在 [0, 1] 区间内的进度。</returns>
        public static float Clamp01(float t)
        {
            return Mathf.Clamp01(t);
        }

        /// <summary>
        /// 线性曲线：原样返回 t。
        /// </summary>
        /// <param name="t">归一化进度。</param>
        /// <returns>夹紧后的 t。</returns>
        public static float Linear(float t)
        {
            t = Clamp01(t);
            return t;
        }

        /// <summary>
        /// 先慢后快的二次缓出：1 - (1-t)^2。
        /// </summary>
        /// <param name="t">归一化进度。</param>
        /// <returns>0..1 的插值结果。</returns>
        public static float OutQuad(float t)
        {
            t = Clamp01(t);
            float u = 1f - t;
            return 1f - u * u;
        }

        /// <summary>
        /// 先慢后快的二次缓入：t^2。
        /// </summary>
        /// <param name="t">归一化进度。</param>
        /// <returns>0..1 的插值结果。</returns>
        public static float InQuad(float t)
        {
            t = Clamp01(t);
            return t * t;
        }

        /// <summary>
        /// 标准回弹缓出（OutBack），c1 = 1.70158，c3 = c1 + 1。
        /// 末段会略微越过 1，用于给「到位」这一刻一点弹性。
        /// </summary>
        /// <param name="t">归一化进度。</param>
        /// <returns>回弹插值结果，末端可略大于 1。</returns>
        public static float OutBack(float t)
        {
            t = Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        /// <summary>
        /// 钟形曲线：0 → 1 → 0，峰值在 t = 0.5（sin(PI * t)）。
        /// 用于文字二次跳这类「鼓一下再落回」的形变。
        /// </summary>
        /// <param name="t">归一化进度。</param>
        /// <returns>0..1 的钟形插值结果。</returns>
        public static float TextHop(float t)
        {
            t = Clamp01(t);
            return Mathf.Sin(Mathf.PI * t);
        }
    }
}
