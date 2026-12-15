using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Runtime.Serialization;

namespace Protobot.Builds {
    [Serializable]
    public class BuildData {
        public string name;
        public string fileName; //the name used to determine path

        public ObjectData[] parts = Array.Empty<ObjectData>();
        public CameraData camera;

        public string lastWriteTime;

        public string version = AppData.Version;

        /// <summary>
        /// Groups made with Edit > Group Selection (#74), as indexes into <see cref="parts"/>.
        /// Optional so builds saved before groups existed still open.
        /// </summary>
        [OptionalField] public int[][] groups;

        public bool CompareData(BuildData data) {
            if (data.parts.Length != parts.Length) {
                return false;
            }

            foreach (ObjectData part in parts) {
                if (!data.parts.Contains(part))
                    return false;
            }

            return GroupsKey(groups) == GroupsKey(data.groups);
        }

        private static string GroupsKey(int[][] groups) {
            if (groups == null) return "";
            return string.Join("|", groups.Select(g => string.Join(",", g.OrderBy(i => i))).OrderBy(s => s));
        }
    }
}