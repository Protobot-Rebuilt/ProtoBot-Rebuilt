using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Protobot {
    public static class GroupManager {
        private static Dictionary<GameObject, HashSet<GameObject>> Graph = new();

        /// <summary>
        /// Forms a connection between a connecting part and a list of given parts
        /// </summary>
        /// <param name="connectingPart"></param>
        /// <param name="objs"></param>
        public static void FormConnection(ConnectingPart connectingPart, List<GameObject> objs) {
            GameObject connectingObj = connectingPart.gameObject;

            Graph.TryAdd(connectingObj, new HashSet<GameObject>());

            foreach (GameObject obj in objs) {
                Graph[connectingObj].Add(obj);
                
                Graph.TryAdd(obj, new HashSet<GameObject>());
                Graph[obj].Add(connectingObj);
            }
        }
        
        /// <summary>
        /// Destroys the connection formed between these two objects
        /// </summary>
        public static void BreakConnection(ConnectingPart connectingPart, GameObject obj) {
            GameObject connectingObj = connectingPart.gameObject;

            if (Graph.ContainsKey(connectingObj))
                Graph[connectingObj].Remove(obj);
            
            if (Graph.ContainsKey(obj))
                Graph[obj].Remove(connectingObj);
        }
        
        /// <summary>
        /// Removes a given object and all of its connections from the group graph
        /// </summary>
        public static void Remove(GameObject obj) {
            if (Graph.ContainsKey(obj)) {
                foreach (GameObject c in Graph[obj]) {
                    Graph[c].Remove(obj);
                }

                Graph.Remove(obj);
            }
        }

        /// <summary>
        /// Forgets every connection. Used when a whole build is unloaded so destroyed parts don't stay in the graph (#20)
        /// </summary>
        public static void Clear() {
            Graph.Clear();
            ManualGraph.Clear();
        }

        // Groups made by the user with Edit > Group Selection (#74). Kept apart from the screw/shaft connections so
        // re-checking a screw's holes (which rebuilds its connections) never removes them.
        private static Dictionary<GameObject, HashSet<GameObject>> ManualGraph = new();

        /// <summary>
        /// Groups the given parts together so they move and get selected as one
        /// </summary>
        public static void GroupManually(IEnumerable<GameObject> objs) {
            var parts = objs.Where(o => o != null).Distinct().ToList();

            foreach (GameObject a in parts) {
                ManualGraph.TryAdd(a, new HashSet<GameObject>());
                foreach (GameObject b in parts)
                    if (a != b) ManualGraph[a].Add(b);
            }
        }

        /// <summary>
        /// Removes the given parts from the groups made with <see cref="GroupManually"/>
        /// </summary>
        public static void UngroupManually(IEnumerable<GameObject> objs) {
            foreach (GameObject obj in objs.ToList()) {
                if (obj == null || !ManualGraph.TryGetValue(obj, out var links)) continue;

                foreach (GameObject other in links)
                    if (other != null && ManualGraph.TryGetValue(other, out var back))
                        back.Remove(obj);

                ManualGraph.Remove(obj);
            }
        }

        public static bool IsManuallyGrouped(GameObject obj) =>
            obj != null && ManualGraph.TryGetValue(obj, out var links) && links.Any(l => l != null);

        /// <summary>
        /// The groups made with <see cref="GroupManually"/>, each as a list of parts (used for saving)
        /// </summary>
        public static List<List<GameObject>> GetManualGroups() {
            var seen = new HashSet<GameObject>();
            var groups = new List<List<GameObject>>();

            foreach (GameObject start in ManualGraph.Keys) {
                if (start == null || seen.Contains(start) || !IsManuallyGrouped(start)) continue;

                var group = new List<GameObject>();
                var stack = new Stack<GameObject>();
                stack.Push(start);
                seen.Add(start);

                while (stack.Count > 0) {
                    GameObject obj = stack.Pop();
                    group.Add(obj);

                    foreach (GameObject next in ManualGraph[obj]) {
                        if (next != null && !seen.Contains(next) && ManualGraph.ContainsKey(next)) {
                            seen.Add(next);
                            stack.Push(next);
                        }
                    }
                }

                groups.Add(group);
            }

            return groups;
        }

        /// <summary>
        /// Gives duplicated parts the same manual groups as the parts they were copied from
        /// </summary>
        public static void CopyManualGroups(List<GameObject> originals, List<GameObject> copies) {
            var map = new Dictionary<GameObject, GameObject>();
            for (int i = 0; i < originals.Count && i < copies.Count; i++)
                if (originals[i] != null) map[originals[i]] = copies[i];

            foreach (var group in GetManualGroups()) {
                var copiedGroup = group.Where(map.ContainsKey).Select(o => map[o]).ToList();
                if (copiedGroup.Count > 1)
                    GroupManually(copiedGroup);
            }
        }

        private static HashSet<GameObject> visited = new();
        
        /// <summary>
        /// Visits all objects connected to the given obj, populates the visited list
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        private static void GetGroup(GameObject obj) {
            visited.Add(obj);

            var connections = Graph.TryGetValue(obj, out var automatic) ? automatic : Enumerable.Empty<GameObject>();
            if (ManualGraph.TryGetValue(obj, out var manual))
                connections = connections.Concat(manual);

            foreach (GameObject c in connections.ToList()) {
                if (c != null && !c.IsDeleted() && !visited.Contains(c)) {
                    GetGroup(c);
                }
            }
        }

        public static bool TryGetGroup(this GameObject obj, out List<GameObject> objs) {
            if ((Graph.ContainsKey(obj) && Graph[obj].Count > 0) || IsManuallyGrouped(obj)) {
                visited.Clear();
                GetGroup(obj);
                objs = visited.ToList();
                
                return true;
            }
            
            objs = null;
            return false;
        }
    }
}