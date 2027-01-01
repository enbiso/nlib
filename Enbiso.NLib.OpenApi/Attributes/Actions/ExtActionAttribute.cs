using System;
using System.Text.Json.Nodes;

namespace Enbiso.NLib.OpenApi.Attributes.Actions
{
    [AttributeUsage(AttributeTargets.Class)]
    public class ExtActionAttribute : ExtAttribute
    {
       
        public ExtActionAttribute(string type, string display, string link) : base("x-action",
            new JsonObject
            {
                ["type"] = JsonValue.Create(type),
                ["display"] = JsonValue.Create(display),
                ["link"] = JsonValue.Create(link),
            })
        {
        }
    }
}