using UnityEngine;

namespace RunningGame.UI
{
    /// <summary>
    /// UI 音效的小型固定对象池，挂在全局常驻对象 "UiSfxPlayer (Global)" 上。
    /// 初始化时一次性创建固定数量的 AudioSource，运行期只取用、不再新建。
    /// 之所以要池子：同一个 AudioSource 上连续 PlayOneShot 会共用同一个 pitch，
    /// 没法做出音高差异；池子让不同 pitch 的一次性音效可以同时发声而互不打断。
    /// 取用与播放路径全程零 GC（不 new、不装箱、不建闭包）。
    /// </summary>
    public class UiSfxPitchPool : MonoBehaviour
    {
        /// <summary>池内固定 AudioSource 的数量（初始化后不再变化）。</summary>
        public const int Capacity = 4;

        private AudioSource[] _sources;
        private float[] _startTimes;

        /// <summary>对象池是否已完成初始化（已创建全部 AudioSource）。</summary>
        public bool IsInitialized => _sources != null;

        /// <summary>池内 AudioSource 的总数，恒等于 <see cref="Capacity"/>。</summary>
        public int Count => Capacity;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// 初始化对象池：一次性创建固定数量的 AudioSource。
        /// 重复调用不会重复创建，播放路径也不会再做任何分配。
        /// </summary>
        public void Initialize()
        {
            if (_sources != null) return;

            _sources = new AudioSource[Capacity];
            _startTimes = new float[Capacity];

            for (int i = 0; i < Capacity; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.dopplerLevel = 0f;
                // 胜利结算会用 AudioListener.pause 做全局静音，UI 音效需要忽略暂停才能照常播放。
                src.ignoreListenerPause = true;
                _sources[i] = src;
                _startTimes[i] = 0f;
            }
        }

        /// <summary>
        /// 取一个可用的 AudioSource：轮询找空闲的（未在播放），
        /// 全部被占用时返回最早开始播放的那个，绝不新建对象。
        /// </summary>
        public AudioSource GetFree()
        {
            if (_sources == null) Initialize();

            for (int i = 0; i < _sources.Length; i++)
            {
                var src = _sources[i];
                if (src == null || !src.isPlaying)
                {
                    _startTimes[i] = Time.unscaledTime;
                    return src;
                }
            }

            // 全部在响：抢最早开始的那个（它的音最接近播完，截断损失最小）。
            int oldest = 0;
            for (int i = 1; i < _sources.Length; i++)
            {
                if (_startTimes[i] < _startTimes[oldest]) oldest = i;
            }

            _startTimes[oldest] = Time.unscaledTime;
            return _sources[oldest];
        }

        /// <summary>
        /// 停止池内所有音效并清空占用状态（重置音量、切场景时使用）。
        /// </summary>
        public void Reset()
        {
            if (_sources == null) return;

            for (int i = 0; i < _sources.Length; i++)
            {
                if (_sources[i] != null) _sources[i].Stop();
                _startTimes[i] = 0f;
            }
        }
    }
}
