using System;

namespace Enbiso.NLib.Idempotency
{
    public class RequestLog
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        /// <summary>
        /// When the request started
        /// </summary>
        public DateTime Time { get; set; }
        /// <summary>
        /// Response of the request, or null while it is in progress
        /// </summary>
        public string Response { get; set; }
    }
}
