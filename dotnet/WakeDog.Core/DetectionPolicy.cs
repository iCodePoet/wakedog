namespace WakeDog.Core;

/// <summary>
/// Turns a stream of scores for one word into separate detections. One spoken word stays above the
/// threshold for several chunks, so after a detection the word is ignored for <c>cooldownMs</c>.
/// </summary>
internal sealed class DetectionPolicy(int triggerFrames, int cooldownMs)
{
    private readonly int _triggerFrames = Math.Max(1, triggerFrames);
    private readonly int _cooldownMs = Math.Max(0, cooldownMs);
    private int _above;
    private long _quietUntilMs = long.MinValue;

    /// <param name="nowMs">The position in the audio stream or any other clock that never goes back.</param>
    public bool Accept(float score, double threshold, long nowMs)
    {
        _above = score >= threshold ? _above + 1 : 0;
        if (_above < _triggerFrames || nowMs < _quietUntilMs) return false;
        _above = 0;
        _quietUntilMs = nowMs + _cooldownMs;
        return true;
    }
}
