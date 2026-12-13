using System.Collections.Generic;

namespace LovePlus.Models
{
    // Pure serialized parameter data, separate from Unity object binding so
    // the AOT field-access generator can inspect the complete DTO graph.
    public sealed class LovePlusNativePhysicsDocument
    {
        public sealed class Model
        {
            public SourceGroup[] groups;
        }

        public sealed class SourceGroup
        {
            public int part;
            public string source;
            public LovePlusPhysicsOverrides overrides;
        }

        public sealed class ReferenceBone
        {
            public int id, parent;
            public float[] local;
        }

        public string schema;
        public int substeps;
        public float maximum_frame_milliseconds;
        public Dictionary<string, Model> models;
        public Dictionary<string, ReferenceBone[]> controller_references;
        public LovePlusPhysicsGroup[] defaults;
        public LovePlusPhysicsGroup[] character_groups;
    }
}
