using System;
using UnityEngine;

namespace Pantheon.Client.Audio
{
    /// <summary>For test runs: logs how loud the game is and then mutes it, so a test makes no noise.</summary>
    public sealed class LevelMeter : MonoBehaviour
    {
        private double _sum;
        private long _count;
        private float _peak, _next = 10f;

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next += 10f;
            double level = _count > 0 ? 10 * Math.Log10(_sum / _count + 1e-12) : -120;
            Debug.Log($"[autoplay] sound level {level:0.0} dB, peak {20 * Mathf.Log10(_peak + 1e-6f):0.0} dB");
            _sum = 0; _count = 0; _peak = 0;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            for (int i = 0; i < data.Length; i++)
            {
                _sum += data[i] * data[i];
                _peak = Math.Max(_peak, Math.Abs(data[i]));
                data[i] = 0;
            }
            _count += data.Length;
        }
    }
}
