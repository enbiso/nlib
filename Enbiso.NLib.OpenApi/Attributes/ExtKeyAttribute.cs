using System;
using System.Text.Json.Nodes;

namespace Enbiso.NLib.OpenApi.Attributes
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public class ExtKeyAttribute : ExtAttribute
    {
        public ExtKeyAttribute() : base("x-key", JsonValue.Create(true))
        {
        }
    }
}