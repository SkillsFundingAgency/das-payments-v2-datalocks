using NServiceBus;
using SFA.DAS.CommitmentsV2.Messages.Events;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    public class MessagingContext
    {
        private IEndpointInstance endpointInstance;

        public MessagingContext()
        {
            this.endpointInstance = TestRunBindings.DASEndpoint;
        }

        public async Task Send<T>(T message)
        {
            await endpointInstance.Publish(message);
        }

        public async Task SendToPayments<T>(T message)
        {
            var paymentsEndpoint = TestRunBindings.PaymentsEndpoint
                ?? throw new InvalidOperationException(
                    "Connection string 'ServiceBusConnectionString' is missing from configuration, so earnings cannot be sent to the Payments service bus.");

            await paymentsEndpoint.Publish(message);
        }
    }
}