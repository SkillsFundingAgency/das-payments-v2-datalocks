using SFA.DAS.Payments.DataLocks.Messages.Events;
using System.Collections.Concurrent;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers
{
    public class PayableEarningEventHandler : IHandleMessages<PayableEarningEvent>
    {
        public static ConcurrentBag<PayableEarningEvent> ReceivedEvents { get; } = new ConcurrentBag<PayableEarningEvent>();

        public Task Handle(PayableEarningEvent message, IMessageHandlerContext context)
        {
            Console.WriteLine($"Received PayableEarningEvent: {message.EarningEventId}");
            ReceivedEvents.Add(message);
            return Task.CompletedTask;
        }

        public static IEnumerable<PayableEarningEvent> GetEvents(Guid eventId) =>
            ReceivedEvents.Where(receivedEvent => receivedEvent.EarningEventId == eventId);
    }
}