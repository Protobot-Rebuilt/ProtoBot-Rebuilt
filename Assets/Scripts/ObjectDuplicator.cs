using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Protobot.StateSystems;
using Protobot.InputEvents;
using Protobot.Outlining;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Protobot {
    public class ObjectDuplicator : MonoBehaviour {
        [SerializeField] private MovementManager movementManager;
        [SerializeField] private InputEvent input;

        private List<GameObject> prevDuplicatedObjs = new List<GameObject>();
        private bool duplicatedOnMove;

        public void Awake() {
            movementManager.OnStartMoving += () => {
                if (input.IsPressed) {
                    if (input.IsKeyPressed("Tab") && input.GetCurrentKeybind() == "Alt") {
                        print("ohyeahj");
                        return;
                    }
                    DuplicateObject();
                    
                    foreach (GameObject obj in prevDuplicatedObjs) {
                        ObjectElement objElement = new ObjectElement(obj);
                        objElement.existing = false;

                        StateSystem.AddElement(objElement);
                    }

                    duplicatedOnMove = true;
                }
            };

            StateSystem.OnChangeState += () => {
                if (duplicatedOnMove) {
                    ObjectElement.AddObjectElements(prevDuplicatedObjs);
                    duplicatedOnMove = false;
                }
            };

            // The copy and the original no longer overlap once the move is done, so connections can form normally again
            movementManager.OnFinishMoving += ReleaseDuplicates;
        }

        private void OnDestroy() {
            ReleaseDuplicates();
        }

        private void DuplicateObject() {
            if (movementManager.MovingObj != null) {
                var movingObjs = movementManager.MovingObj.GetConnectedObjects(true, true);
                prevDuplicatedObjs = DuplicateParts(movingObjs);
            }
        }

        /// <summary>
        /// Clones the given parts in place. Until <see cref="ReleaseDuplicates"/> is called the clones can only connect
        /// to each other, so they don't get linked to the originals they are sitting on top of (#103).
        /// </summary>
        public static List<GameObject> DuplicateParts(List<GameObject> objs) {
            var clones = new List<GameObject>();

            foreach (GameObject obj in objs) {
                GameObject clone = Instantiate(obj, obj.transform.position, obj.transform.rotation);
                clone.DisableOutline();
                if(clone.name != "MultiPivot(Clone)")
                {
                    clone.GetComponent<Renderer>().material = new Material(obj.GetComponent<Renderer>().material);
                }
                clones.Add(clone);
            }

            HoleDetector.Isolate(clones);
            GroupManager.CopyManualGroups(objs, clones); // the copy keeps the groups made with Group Selection (#74)
            return clones;
        }

        public static void ReleaseDuplicates() => HoleDetector.ClearIsolation();
    }
}
