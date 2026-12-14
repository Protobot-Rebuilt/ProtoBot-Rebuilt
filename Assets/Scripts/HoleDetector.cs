using System.Collections.Generic;
using System.Linq;
using System;
using System.Collections;
using UnityEngine;
using Protobot.StateSystems;

namespace Protobot {
    public class HoleDetector : MonoBehaviour {
        public HashSet<HoleCollider> holes = new HashSet<HoleCollider>();
        [SerializeField] HoleCollider.HoleType targetHoleType;

        private void Update() {
            var allHoles = new HashSet<HoleCollider>(holes);
            foreach (var holeCollider in allHoles) {
                if (holeCollider.gameObject.IsDeleted())
                    RemoveHole(holeCollider);
            }
        }

        public bool TargetHoleFound => TargetHoleCount > 0;
        public int TargetHoleCount { get; private set; } = 0;

        public Action OnAddHole; // Runs whenever any hole gets added to this hole detector
        public Action OnAddTargetHole; // Runs when a target hole is added to this hole detector
        public Action OnRemoveHole; // Runs whenever any hole gets removed from this hole detector
        public Action OnRemoveTargetHole; // Runs when a target hole is added to this hole detector
        
        private void Start() {
            TargetHoleCount = 0;
            holes.Clear();
        }
        
        /// <summary>
        /// Makes sure to wait until all holes have been added before deciding to add a target hole
        /// Due to the randomness of OnTriggerStay
        /// </summary>
        /// <returns></returns>
        IEnumerator WaitAddTargetHole() {
            yield return new WaitForEndOfFrame();
            OnAddTargetHole?.Invoke();
        }

        public List<GameObject> GetObjects() {
            return holes.Select(col => col.holeData.part).ToList();
        }

        /// <summary>
        /// Returns the list of holes detected in order from distance to the connecting part
        /// </summary>
        /// <returns></returns>
        public List<HoleCollider> GetOrderedHoles() {
            return holes.OrderBy(x => Vector3.Distance(transform.parent.position, x.transform.position))
                        .ToList();
        }

        public void RemoveAll() {
            var allHoles = new List<HoleCollider>(holes);
            
            foreach (HoleCollider hole in allHoles) {
                RemoveHole(hole);
            }
        }

        //Returns true if a hole is intersecting any other hole current detected by holeDetector
        public bool IsHoleIntersecting(HoleCollider otherHole) {
            if (!holes.Contains(otherHole)) {
                foreach (HoleCollider hole in holes) {
                    if (HolesOverlap(hole, otherHole))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns true if the volumes of two holes overlap (shrunk slightly so holes that only touch, like the holes of
        /// two stacked parts, don't count).
        /// Uses each hole's oriented box instead of world axis-aligned bounds: the AABB of a tilted hole is far bigger than
        /// the hole, so on parts that weren't horizontal/vertical every stacked hole looked "intersecting", got rejected,
        /// and screws/shafts never connected the parts (#79).
        /// </summary>
        public static bool HolesOverlap(HoleCollider a, HoleCollider b) {
            const float shrink = 0.005f; // same 0.01 total shrink the old AABB check used

            GetOrientedBox(a, shrink, out Vector3 aCenter, out Vector3[] aAxes, out Vector3 aExtents);
            GetOrientedBox(b, shrink, out Vector3 bCenter, out Vector3[] bAxes, out Vector3 bExtents);

            Vector3 offset = bCenter - aCenter;

            // Separating axis test: the 3 face axes of each box plus the 9 edge cross products
            for (int i = 0; i < 3; i++) {
                if (IsSeparatingAxis(aAxes[i], offset, aAxes, aExtents, bAxes, bExtents)) return false;
                if (IsSeparatingAxis(bAxes[i], offset, aAxes, aExtents, bAxes, bExtents)) return false;
            }

            for (int i = 0; i < 3; i++) {
                for (int j = 0; j < 3; j++) {
                    Vector3 axis = Vector3.Cross(aAxes[i], bAxes[j]);
                    if (axis.sqrMagnitude < 1e-8f) continue; // parallel edges, already covered by the face axes
                    if (IsSeparatingAxis(axis.normalized, offset, aAxes, aExtents, bAxes, bExtents)) return false;
                }
            }

            return true;
        }

        private static void GetOrientedBox(HoleCollider hole, float shrink, out Vector3 center, out Vector3[] axes, out Vector3 extents) {
            Transform t = hole.transform;
            Mesh mesh = hole.GetComponent<MeshCollider>().sharedMesh;
            Bounds localBounds = mesh != null ? mesh.bounds : new Bounds(Vector3.zero, Vector3.one);

            center = t.TransformPoint(localBounds.center);
            axes = new[] { t.right, t.up, t.forward };

            Vector3 scale = t.lossyScale;
            extents = new Vector3(
                Mathf.Max(0, Mathf.Abs(localBounds.extents.x * scale.x) - shrink),
                Mathf.Max(0, Mathf.Abs(localBounds.extents.y * scale.y) - shrink),
                Mathf.Max(0, Mathf.Abs(localBounds.extents.z * scale.z) - shrink));
        }

        private static bool IsSeparatingAxis(Vector3 axis, Vector3 offset, Vector3[] aAxes, Vector3 aExtents, Vector3[] bAxes, Vector3 bExtents) {
            float aRadius = aExtents.x * Mathf.Abs(Vector3.Dot(aAxes[0], axis)) +
                            aExtents.y * Mathf.Abs(Vector3.Dot(aAxes[1], axis)) +
                            aExtents.z * Mathf.Abs(Vector3.Dot(aAxes[2], axis));

            float bRadius = bExtents.x * Mathf.Abs(Vector3.Dot(bAxes[0], axis)) +
                            bExtents.y * Mathf.Abs(Vector3.Dot(bAxes[1], axis)) +
                            bExtents.z * Mathf.Abs(Vector3.Dot(bAxes[2], axis));

            return Mathf.Abs(Vector3.Dot(offset, axis)) >= aRadius + bRadius;
        }

        /// <summary>
        /// Parts that were just duplicated on top of their originals. While this is set, connecting parts only connect
        /// within their own copy: otherwise a cloned screw/shaft could grab a free hole of the original (or of whatever
        /// else sits in the same spot) and permanently link the copy to it (#103).
        /// </summary>
        private static readonly HashSet<GameObject> isolatedParts = new HashSet<GameObject>();

        public static void Isolate(IEnumerable<GameObject> parts) {
            isolatedParts.Clear();
            foreach (var part in parts)
                if (part != null) isolatedParts.Add(part);
        }

        public static void ClearIsolation() => isolatedParts.Clear();

        private bool CanConnectTo(HoleCollider hole) {
            if (isolatedParts.Count == 0) return true;

            GameObject owner = transform.parent != null ? transform.parent.gameObject : null;
            return isolatedParts.Contains(owner) == isolatedParts.Contains(hole.holeData.part);
        }

        private void OnTriggerStay(Collider other) {
            if (other.TryGetComponent(out HoleCollider hole))
                if (!hole.IsOccupied && CanConnectTo(hole) && !IsHoleIntersecting(hole))
                    AddHole(hole);
        }

        private void OnTriggerExit(Collider other) {
            if (other.TryGetComponent(out HoleCollider hole))
                if (hole.IsOccupiedBy(this))
                    RemoveHole(hole);
        }

        public void RemoveHole(HoleCollider hole) {
            holes.Remove(hole);
            hole.RemoveDetector(this);

            if (IsTargetHole(hole)) {
                TargetHoleCount--;
                OnRemoveTargetHole?.Invoke();
            }
            
            OnRemoveHole?.Invoke();
        }

        public bool IsTargetHole(HoleCollider hole) => hole.holeType == targetHoleType;

        public void AddHole(HoleCollider hole) {
            holes.Add(hole);
            hole.AddDetector(this);

            if (IsTargetHole(hole)) {
                TargetHoleCount++;
                StartCoroutine(WaitAddTargetHole());
            }
            
            OnAddHole?.Invoke();
        }

        public static HoleDetector Create(Transform parent, float length, HoleCollider.HoleType targetHoleType) {
            var newGameObject = new GameObject("Hole Detector");
            newGameObject.layer = HoleCollider.HOLE_COLLISIONS_LAYER;

            Rigidbody rb = newGameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;

            CapsuleCollider collider = newGameObject.AddComponent<CapsuleCollider>();
            collider.isTrigger = true;
            collider.radius = 0.01f;
            collider.height = length;

            newGameObject.transform.position = parent.position;
            newGameObject.transform.up = parent.forward;

            newGameObject.transform.SetParent(parent);

            HoleDetector holeDetector = newGameObject.AddComponent<HoleDetector>();
            holeDetector.targetHoleType = targetHoleType;

            return holeDetector;
        }

        public void ClearEvents() {
            OnAddHole = null;
            OnAddTargetHole = null;
            
            OnRemoveHole = null;
            OnRemoveTargetHole = null;
        }
    }
}