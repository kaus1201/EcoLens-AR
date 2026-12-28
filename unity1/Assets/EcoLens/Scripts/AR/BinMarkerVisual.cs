using TMPro;
using UnityEngine;

namespace EcoLens.AR
{
    /// <summary>
    /// Controls world-space label facing and subtle idle animation on a spawned AR disposal bin.
    /// </summary>
    public class BinMarkerVisual : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private Transform animatedVisualRoot;
        [SerializeField] private Transform labelBillboardRoot;
        [SerializeField] private float bobAmplitude = 0.008f;
        [SerializeField] private float bobFrequency = 2.0f;

        private Vector3 _initialVisualLocalPos;
        private bool _hasCachedLocalPos;
        private Camera _mainCamera;
        private Transform _arrow;
        private LineRenderer ring;
        private Material highlight;
        private void OnDestroy() { if(highlight) Destroy(highlight); }
        private void Accent(Color tint)
        {
            if(!_arrow) return;
            var strokes=_arrow.GetComponentsInChildren<MeshRenderer>();
            if(strokes.Length==0) return;
            highlight=new Material(strokes[0].sharedMaterial);
            highlight.color=Color.Lerp(tint,Color.white,.35f);
            highlight.EnableKeyword("_EMISSION");
            foreach(var s in strokes) s.sharedMaterial=highlight;
            var go=new GameObject("Bin footprint");
            go.transform.SetParent(transform,false);
            ring=go.AddComponent<LineRenderer>();
            ring.useWorldSpace=false;
            ring.loop=true;
            ring.sharedMaterial=highlight;
            ring.positionCount=64;
            for(int i=0;i<64;i++){
                float a=i*Mathf.PI/32;
                ring.SetPosition(i,new Vector3(.089f*Mathf.Cos(a),.002f,.089f*Mathf.Sin(a)));
            }
        }
        private Vector3 _fullScale;
        private float _started;

        private void CreateArrow()
        {
            if (animatedVisualRoot == null || labelBillboardRoot == null) return;
            var diamond = animatedVisualRoot.Find("PointerDiamond");
            if (diamond == null) return;
            diamond.gameObject.SetActive(false);
            _arrow = new GameObject("Drop arrow").transform;
            _arrow.SetParent(labelBillboardRoot, false);
            AddStroke(diamond, 0, .012f, 0, .041f);
            AddStroke(diamond, -.010f, -.010f, 45, .032f);
            AddStroke(diamond, .010f, -.010f, -45, .032f);
        }

        private void AddStroke(Transform source, float x, float y, float angle, float length)
        {
            var stroke = Instantiate(source, _arrow);
            stroke.localPosition = new Vector3(x, y, 0);
            stroke.localRotation = Quaternion.Euler(0, 0, angle);
            stroke.localScale = new Vector3(.009f, length, .009f);
            stroke.gameObject.SetActive(true);
        }

        private void Awake()
        {
            CacheInitialTransform();
        }

        public void Configure(string title, string subtitle, Color accentColor)
        {
            CacheInitialTransform();

            _fullScale = transform.localScale;
            _started = Time.unscaledTime;
            CreateArrow();
            Accent(accentColor);

            if (titleLabel != null)
            {
                titleLabel.text = title ?? string.Empty;
                titleLabel.color = accentColor;
            }

            if (subtitleLabel != null)
            {
                subtitleLabel.text = subtitle ?? string.Empty;
            }
        }

        private void LateUpdate()
        {
            float elapsed = Time.unscaledTime - _started;
            if(ring){
                float pulse=.5f+.5f*Mathf.Sin(elapsed*4);
                ring.widthMultiplier=.003f+.0015f*pulse;
                if(highlight.HasProperty("_EmissionColor"))
                    highlight.SetColor("_EmissionColor",highlight.color*(.35f+pulse));
            }
            if (_fullScale != Vector3.zero)
                transform.localScale = _fullScale * Mathf.SmoothStep(.08f, 1f, elapsed / .38f);
            if (_arrow != null)
                _arrow.localPosition = new Vector3(0, -.072f + .011f * Mathf.Cos(elapsed * 5f), 0);

            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }

            if (animatedVisualRoot != null && _hasCachedLocalPos)
            {
                float offsetY = Mathf.Sin(Time.time * bobFrequency) * bobAmplitude;
                animatedVisualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, offsetY, 0f);
            }

            if (labelBillboardRoot != null && _mainCamera != null)
            {
                // Compute true screen-space forward and up in world coordinates so the 3D text
                // always remains horizontal and readable regardless of camera roll or projection matrix.
                Vector3 pMid = _mainCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, 1f));
                Vector3 pFar = _mainCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, 2f));
                Vector3 pTop = _mainCamera.ViewportToWorldPoint(new Vector3(0.5f, 1f, 1f));
                Vector3 pBot = _mainCamera.ViewportToWorldPoint(new Vector3(0.5f, 0f, 1f));

                Vector3 screenForward = pFar - pMid;
                Vector3 screenUp = pTop - pBot;

                if (screenForward.sqrMagnitude > 0.0001f && screenUp.sqrMagnitude > 0.0001f)
                {
                    labelBillboardRoot.rotation = Quaternion.LookRotation(screenForward.normalized, screenUp.normalized);
                }
            }
        }

        private void CacheInitialTransform()
        {
            if (_hasCachedLocalPos || animatedVisualRoot == null)
            {
                return;
            }

            _initialVisualLocalPos = animatedVisualRoot.localPosition;
            _hasCachedLocalPos = true;
        }
    }
}
