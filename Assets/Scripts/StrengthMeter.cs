using UnityEngine;

public class StrengthMeter : MonoBehaviour
{
    [SerializeField] private Transform strengthMeterBar;
    private SpriteRenderer barRenderer;
    private Vector3 fullScale;
    private Vector3 fullPosition;
    private float spriteBottom;
    private bool initialized;

    // Created on a successful long-note hit; the owning Note controls its lifetime.
    private void Awake()
    {
        SetForce(0, 1);
    }

    public void SetForce(double force, double targetForce)
    {
        if (!initialized)
        {
            if (strengthMeterBar == null ||
                !strengthMeterBar.TryGetComponent(out barRenderer) || barRenderer.sprite == null)
            {
                Debug.LogWarning("StrengthMeter needs a bar with a SpriteRenderer and sprite.", this);
                return;
            }

            fullScale = strengthMeterBar.localScale;
            fullPosition = strengthMeterBar.localPosition;
            spriteBottom = barRenderer.sprite.bounds.min.y;
            initialized = true;
        }

        float fill = 0;
        if (!double.IsNaN(force) && !double.IsInfinity(force) &&
            !double.IsNaN(targetForce) && !double.IsInfinity(targetForce) && targetForce > 0)
        {
            fill = (float)System.Math.Max(0, System.Math.Min(1, force / targetForce));
        }

        Vector3 scale = fullScale;
        scale.y *= fill;
        strengthMeterBar.localScale = scale;
        // Compensate for the sprite pivot so the bottom edge stays at its authored position.
        strengthMeterBar.localPosition = fullPosition + strengthMeterBar.localRotation *
            (Vector3.up * spriteBottom * (fullScale.y - scale.y));
        barRenderer.enabled = fill > 0;
    }
}
