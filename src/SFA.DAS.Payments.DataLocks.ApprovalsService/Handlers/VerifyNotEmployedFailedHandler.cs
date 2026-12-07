using Autofac;
using NServiceBus;
using NServiceBus.Faults;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.Application.Infrastructure.Ioc;
using SFA.DAS.Payments.Application.Infrastructure.Logging;
using SFA.DAS.Payments.Application.Infrastructure.Telemetry;
using SFA.DAS.Payments.DataLocks.Application.Services;
using System.Threading.Tasks;

namespace SFA.DAS.Payments.DataLocks.ApprovalsService.Handlers;

public class VerifyNotEmployedFailedHandler : BaseApprovalsMessageHandler<VerifyNotEmployedFailed>
{
    public VerifyNotEmployedFailedHandler(ITelemetry telemetry, IPaymentLogger logger, IContainerScopeFactory factory) : base(telemetry, logger, factory)
    {
    }

    protected override async Task HandleMessage(VerifyNotEmployedFailed message, IMessageHandlerContext context, ILifetimeScope scope)
    {
        Logger.LogDebug($"Received VerifyNotEmployedFailed. Apprenticeship Id: {message.ApprenticeshipId}, CorrelationId: {message.CorrelationId}, Failure Id: {message.FailureId}, Failure Reason: {message.FailureReason}.");

        var processor = scope.Resolve<IApprenticeshipHiringPaymentProcessor>();
        await processor.ProcessFailed(message);

        Logger.LogInfo($"Finished handling VerifyNotEmployedFailed. Apprenticeship Id: {message.ApprenticeshipId}, CorrelationId: {message.CorrelationId}, Failure Id: {message.FailureId}, Failure Reason: {message.FailureReason}.");
    }
}