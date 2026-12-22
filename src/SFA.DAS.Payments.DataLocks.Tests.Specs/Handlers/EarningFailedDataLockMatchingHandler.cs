using SFA.DAS.Payments.DataLocks.Messages.Events;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers
{
    public class EarningFailedDataLockMatchingHandler : IHandleMessages<EarningFailedDataLockMatching>
    {
        public static ConcurrentBag<EarningFailedDataLockMatching> ReceivedEvents { get; } =
            new ConcurrentBag<EarningFailedDataLockMatching>();

        public Task Handle(EarningFailedDataLockMatching message, IMessageHandlerContext context)
        {
            Console.WriteLine($"Received Earning Failed DataLock Matching event: {message.Ukprn}, uln: {message.Learner.Uln}, return: {message.CollectionPeriod.AcademicYear}-{message.CollectionPeriod.Period}, Course: {message.LearningAim.LearningType} - {message.LearningAim.CourseCode}");
            ReceivedEvents.Add(message);
            return Task.CompletedTask;
        }

        public static IEnumerable<EarningFailedDataLockMatching> GetEvents(Guid eventId) =>
            ReceivedEvents.Where(receivedEvent => receivedEvent.EarningEventId == eventId);
    }
}