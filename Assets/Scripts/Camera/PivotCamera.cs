using UnityEngine;
using DG.Tweening;

namespace Protobot {
    public class PivotCamera : MonoBehaviour {
        public static PivotCamera Main;
        [SerializeField] public new Camera camera;

        //Moving values
        public bool moving => DOTween.IsTweening(transform) || orbiting;

        // Orbit smoothing is done here instead of with a tween so it can be stopped the moment the mouse is
        // released; a 0.4s tween towards the accumulated target kept the camera gliding after release (#85)
        private Vector3 smoothedOrbitRot;
        public bool orbiting { get; private set; }
        [SerializeField] private float orbitSmoothSpeed = 20f;

        private Tweener zoomTween;
        public bool zooming => zoomTween != null ? zoomTween.active : false;

        public Vector3 cameraPosition => camera.transform.localPosition;
        public Vector3 focusPosition => transform.position;
        public float focusDistance => cameraPosition.z;
        public Vector3 lookAngle => transform.eulerAngles;
        public Vector3 orbitRot;

        private Vector3 panPos = Vector3.zero;


        [CacheComponent] private ProjectionSwitcher projectionSwitcher;
        private IPivotCameraInput[] inputs;
        private float zoomDistance;
        public bool invertZoom = false;
        public float snapSensitivity;

        void Start() {
            orbitRot = transform.eulerAngles;
            smoothedOrbitRot = orbitRot;

            var mainCams = GameObject.FindGameObjectsWithTag("MainCamera");

            foreach (GameObject cam in mainCams) {
                if (cam.GetComponent<PivotCamera>() != null) {
                    Main = cam.GetComponent<PivotCamera>();
                    break;
                }
            }

            if (Main == null) Debug.LogError("MAIN PIVOT CAMERA REFERENCE MISSING");

            SetupInputs();

            zoomDistance = -cameraPosition.z;
        }

        void Update() {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.homeKey.wasPressedThisFrame && !InputEvents.InputEvent.IsTypingInTextField())
                GoHome();

            if (orbiting) {
                smoothedOrbitRot = Vector3.Lerp(smoothedOrbitRot, orbitRot, 1 - Mathf.Exp(-orbitSmoothSpeed * Time.deltaTime));

                if (Vector3.Distance(smoothedOrbitRot, orbitRot) < 0.01f) {
                    smoothedOrbitRot = orbitRot;
                    orbiting = false;
                }

                transform.rotation = Quaternion.Euler(smoothedOrbitRot);
            }

            if (projectionSwitcher != null && projectionSwitcher.isOrtho) {
                camera.orthographicSize = -cameraPosition.z / 2;
                OrbitSnap();
            }
        }

        public void SetupInputs() {
            inputs = GetComponents<IPivotCameraInput>();

            foreach (IPivotCameraInput input in inputs) {
                input.updateOrbit += OrbitControl;
                input.updatePan += PanControl;
                input.updateZoom += ZoomControl;
            }
        }

        public void SetTransform(Vector3 newPos, Vector3 newAngle, float newDistance) {
            transform.position = newPos;

            transform.eulerAngles = newAngle;
            orbitRot = transform.eulerAngles;
            smoothedOrbitRot = orbitRot;
            orbiting = false;

            Vector3 newCamPos = camera.transform.localPosition;
            newCamPos.z = newDistance;
            zoomDistance = -newDistance;

            camera.transform.localPosition = newCamPos;

            panPos = transform.position;
        }

        //HOME
        public static readonly Vector3 HomePosition = Vector3.zero;
        public static readonly Vector3 HomeAngle = new Vector3(30, 45, 0);
        public const float HomeDistance = 15;

        /// <summary>
        /// Smoothly brings the camera back to the origin with the default view angle and zoom (#93)
        /// </summary>
        public void GoHome() {
            MoveFocusPosition(HomePosition);

            // pick the equivalent of the home angle closest to the current one so the camera doesn't spin around
            Vector3 current = orbiting ? smoothedOrbitRot : orbitRot;
            orbitRot = new Vector3(
                HomeAngle.x + 360 * Mathf.Round((current.x - HomeAngle.x) / 360),
                HomeAngle.y + 360 * Mathf.Round((current.y - HomeAngle.y) / 360),
                HomeAngle.z);
            smoothedOrbitRot = current;
            orbiting = true;

            zoomDistance = HomeDistance;
            Vector3 newPos = cameraPosition;
            newPos.z = -zoomDistance;
            zoomTween = camera.transform.DOLocalMove(newPos, 0.4f);
        }

        public void MoveFocusPosition(Vector3 newFocusPos) {
            panPos = newFocusPos;
            transform.DOMove(newFocusPos, 0.4f);
        }

        //ZOOM
        public void ZoomControl(float input) {
            input *= (zoomDistance * 0.3f);
            
            int inverted = 1;
            if (invertZoom) inverted = -1;

            zoomDistance += -input * inverted;
            zoomDistance = Mathf.Clamp(zoomDistance, 0.5f, 1000f);

            Vector3 newPos = cameraPosition;
            newPos.z = -zoomDistance;
            zoomTween = camera.transform.DOLocalMove(newPos, 0.4f);
        }
        
        public void SetInvertZoom(bool value) {
            invertZoom = value;
        }


        //ORBIT
        public void OrbitControl(Vector2 orbitValue) {
            orbitRot += new Vector3(orbitValue.x, orbitValue.y, 0);
            orbiting = true;
        }

        /// <summary>
        /// Stops the camera where it currently is instead of letting it glide to the remaining orbit target
        /// </summary>
        public void StopOrbit() {
            orbitRot = smoothedOrbitRot;
            orbiting = false;
        }

        public void OrbitSnap() {
            Vector3 snapVector = lookAngle.Round(90);
            if (Vector3.Distance(snapVector, lookAngle) < snapSensitivity && !moving)
                transform.DOLocalRotate(snapVector, 0.25f).OnComplete(() => {
                    // keep the orbit target in sync so the next orbit continues from the snapped angle
                    orbitRot = transform.eulerAngles;
                    smoothedOrbitRot = orbitRot;
                });
        }

        //PAN
        public void PanControl(Vector2 panValue) {
            float zoomFactor = zoomDistance / 5; // makes panning adjust by zoom distance, closer zoom should be less pan distance covered
            panPos += ((transform.right * -panValue.x) + (transform.up * -panValue.y)) * zoomFactor;
            transform.DOMove(panPos, 0.25f);
        }
    }
}