using UnityEngine;

[RequireComponent(typeof(Note), typeof(SpriteRenderer))]
public class LongNote : MonoBehaviour
{
    [SerializeField] private Transform sustainBody;
    [SerializeField] private float bodyWidth = 0.3f;
    private SpriteRenderer bodyRenderer;
    private SpriteRenderer headRenderer;

    public bool IsConfigured => sustainBody != null && sustainBody.parent == transform &&
        sustainBody.TryGetComponent<SpriteRenderer>(out var renderer) && renderer.sprite != null;

    private void Awake()
    {
        headRenderer = GetComponent<SpriteRenderer>();
        if (!IsConfigured)
        {
            Debug.LogError("LongNote needs a SustainBody child with a sprite.", this);
            return;
        }

        bodyRenderer = sustainBody.GetComponent<SpriteRenderer>();
    }

    public void SetHeadVisible(bool visible)
    {
        headRenderer.enabled = visible;
    }

    public void SetSustainDirection(Vector3 worldDirection)
    {
        if (bodyRenderer == null)
        {
            return;
        }

        Vector3 localDirection = sustainBody.parent.InverseTransformVector(worldDirection).normalized;
        sustainBody.localRotation = Quaternion.FromToRotation(Vector3.up, localDirection);
    }

    // Height and width are world units, independent of sprite dimensions and parent scale.
    public void SetSustainHeight(float height)
    {
        if (bodyRenderer == null)
        {
            return;
        }

        height = Mathf.Max(0, height);
        bodyRenderer.enabled = height > 0;
        Bounds bounds = bodyRenderer.sprite.bounds;
        Quaternion rotation = sustainBody.localRotation;
        Transform parent = sustainBody.parent;
        float parentWidth = parent.TransformVector(rotation * Vector3.right).magnitude;
        float parentHeight = parent.TransformVector(rotation * Vector3.up).magnitude;

        // Scale the sprite's native bounds to the requested world dimensions.
        sustainBody.localScale = new Vector3(
            bodyWidth / (bounds.size.x * parentWidth),
            height / (bounds.size.y * parentHeight),
            1f
        );

        // Anchor its near edge at the head, including sprites with an off-center pivot.
        sustainBody.localPosition = rotation * new Vector3(
            -bounds.center.x * sustainBody.localScale.x,
            -bounds.min.y * sustainBody.localScale.y,
            0
        );
    }
}
