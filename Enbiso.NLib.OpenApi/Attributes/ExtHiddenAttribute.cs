using System;
using System.Text.Json.Nodes;

namespace Enbiso.NLib.OpenApi.Attributes
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public class ExtHiddenAttribute : ExtAttribute
    {
        public ExtHiddenAttribute() : base("x-hidden", JsonValue.Create(true))
        {
        }
    }
}