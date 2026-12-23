using System.Threading.Tasks;
using Autofac;
using NServiceBus;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.Application.Infrastructure.Ioc;
using SFA.DAS.Payments.Application.Infrastructure.Logging;
using SFA.DAS.Payments.Application.Infrastructure.Telemetry;
using SFA.DAS.Payments.Core;
using SFA.DAS.Payments.DataLocks.Application.Services;
using SFA.DAS.Payments.DataLocks.Messages.Events;

namespace SFA.DAS.Payments.DataLocks.ApprovalsService.Handlers
{
    public class VerifyEmploymentCompletedHandler : BaseApprovalsMessageHandler<VerifyEmploymentCompleted>
    {
        public VerifyEmploymentCompletedHandler(ITelemetry telemetry, IPaymentLogger logger, IContainerScopeFactory factory) : base(telemetry, logger, factory)
        {
        }

        protected override async Task HandleMessage(VerifyEmploymentCompleted message, IMessageHandlerContext context, ILifetimeScope scope)
        {
            Logger.LogDebug($"Handling VerifyEmploymentCompleted for Apprenticeship Id: {message.ApprenticeshipId}, CorrelationId: {message.CorrelationId}.");

            var processor = scope.Resolve<IApprenticeshipHiringPaymentProcessor>();
            await processor.ProcessInstalmentCompleted(message);

            Logger.LogInfo($"Finished handling VerifyEmploymentCompleted for Apprenticeship Id: {message.ApprenticeshipId}, CorrelationId: {message.CorrelationId}.");
        }
    }
}
