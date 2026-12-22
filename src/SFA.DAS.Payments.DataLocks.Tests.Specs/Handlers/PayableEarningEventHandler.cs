using System.Collections.Concurrent;
using SFA.DAS.Payments.DataLocks.Messages.Events;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;

public sealed class PayableEarningEventHandler : IHandleMessages<PayableEarningEvent>
{
    private static readonly ConcurrentDictionary<Guid, TaskCompletionSource<PayableEarningEvent>> ExpectedEvents = new();

    public static Task<PayableEarningEvent> Expect(Guid earningEventId)
    {
        var completion = new TaskCompletionSource<PayableEarningEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!ExpectedEvents.TryAdd(earningEventId, completion))
        {
            throw new InvalidOperationException($"Already waiting for earnings event {earningEventId}.");
        }

        return completion.Task;
    }

    public static void Forget(Guid earningEventId) => ExpectedEvents.TryRemove(earningEventId, out _);

    public Task Handle(PayableEarningEvent message, IMessageHandlerContext context)
    {
        if (ExpectedEvents.TryGetValue(message.EarningEventId, out var completion))
        {
            completion.TrySetResult(message);
        }

        return Task.CompletedTask;
    }
}