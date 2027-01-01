using System.Threading;
using System.Threading.Tasks;

namespace Enbiso.NLib.Domain.Events
{
    /// <summary>
    /// Domain event
    /// </summary>
    public interface IDomainEvent: IEntityEvent
    {
    }

    /// <summary>
    /// Handles a domain event, and the events derived from it
    /// </summary>
    /// <typeparam name="TDomainEvent"></typeparam>
    public interface IDomainEventHandler<in TDomainEvent>
        where TDomainEvent: IDomainEvent
    {
        Task Handle(TDomainEvent notification, CancellationToken cancellationToken);
    }
}
