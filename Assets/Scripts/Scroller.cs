using UnityEngine;
using UnityEngine.UI;

public class Scroller : MonoBehaviour
{
    [SerializeField] private RawImage _img;
    [SerializeField] private float _x, _y;

    void Update()
    {
        Rect rect = _img.rectTransform.rect;

        float tilesX = rect.width / _img.texture.width;
        float tilesY = rect.height / _img.texture.height;

        _img.uvRect = new Rect(
            _img.uvRect.position + new Vector2(_x, _y) * Time.deltaTime,
            new Vector2(5, 5)
        );
    }
}