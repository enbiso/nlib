namespace Enbiso.NLib.EventBus.RabbitMq
{
    public class RabbitMqOption
    {
        /// <summary>
        /// Server host
        /// </summary>
        public string Server { get; set; } = "localhost";
        /// <summary>
        /// Server Port
        /// </summary>
        public int Port { get; set; } = 5672;
        /// <summary>
        /// Username
        /// </summary>
        public string Username { get; set; }
        /// <summary>
        /// Password
        /// </summary>
        public string Password { get; set; }
        /// <summary>
        /// Virtual hosts
        /// </summary>
        public string VirtualHost { get; set; }
        /// <summary>
        /// Rabbit server connection retries
        /// </summary>
        public int RetryCount { get; set; } = 5;
        /// <summary>
        /// Message publish retries
        /// </summary>
        public int PublishRetryCount { get; set; } = 5;
        /// <summary>
        /// Client (Queue) name
        /// </summary>
        public string Client { get; set; }
        /// <summary>
        /// Queue for events that can't be processed. Defaults to "{Client}.dead-letter".
        /// Used when the failure mode is <see cref="EventFailureMode.DeadLetter"/>.
        /// </summary>
        public string DeadLetterQueue { get; set; }
        /// <summary>
        /// Default exchange to publish to
        /// </summary>
        public string PublishExchange { get; set; }
        /// <summary>
        /// Client brokers name
        /// </summary>        
        public string[] Exchanges { get; set; }
    }
}