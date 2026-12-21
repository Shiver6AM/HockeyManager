#if UNITY_5_3_OR_NEWER || HGM_NEWTONSOFT
using System;

// Unity has no System.Text.Json. The contract classes keep their System.Text.Json attributes, and
// these stand-ins let them compile there; ContractJson's Newtonsoft path reads them.
namespace System.Text.Json.Serialization
{
    internal enum JsonIgnoreCondition
    {
        Never = 0,
        Always = 1,
        WhenWritingDefault = 2,
        WhenWritingNull = 3,
    }

    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    internal sealed class JsonIgnoreAttribute : Attribute
    {
        public JsonIgnoreCondition Condition { get; set; } = JsonIgnoreCondition.Always;
    }
}
#endif
