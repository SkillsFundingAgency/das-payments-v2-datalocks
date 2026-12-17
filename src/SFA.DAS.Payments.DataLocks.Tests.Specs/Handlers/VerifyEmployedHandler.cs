using System.Collections.Concurrent;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;

public class VerifyEmployedHandler : IHandleMessages<VerifyEmployed>
{
    public static ConcurrentBag<VerifyEmployed> ReceivedMessages = new ConcurrentBag<VerifyEmployed>();

    public Task Handle(VerifyEmployed message, IMessageHandlerContext context)
    {
        Console.WriteLine($"Received VerifyEmployed: {message.ApprenticeshipId}, {message.CorrelationId}, {message.GetType().FullName}");
        ReceivedMessages.Add(message);
        return Task.CompletedTask;
    }

    public static IEnumerable<VerifyEmployed> GetMessages(long apprenticeshipId)
    {
        return ReceivedMessages.Where(message => message.ApprenticeshipId == apprenticeshipId);
    }
}
