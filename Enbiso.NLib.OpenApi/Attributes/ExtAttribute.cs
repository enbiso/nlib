using System;
using System.Text.Json.Nodes;

namespace Enbiso.NLib.OpenApi.Attributes
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Class | AttributeTargets.Field |
                    AttributeTargets.Enum)]
    public class ExtAttribute : Attribute
    {
        public readonly string Name;
        public readonly JsonNode Value;

        public ExtAttribute(string name, JsonNode value)
        {
            Name = name.StartsWith("x-") ? name : "x-" + name;
            Value = value;
        }
    }
}