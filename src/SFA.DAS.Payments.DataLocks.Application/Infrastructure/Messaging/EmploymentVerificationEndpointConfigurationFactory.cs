using System;
using NServiceBus;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.Payments.Core.Configuration;

namespace SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging
{
    public interface IEmploymentVerificationEndpointConfigurationFactory
    {
        EndpointConfiguration Create();
    }

    public class EmploymentVerificationEndpointConfigurationFactory : IEmploymentVerificationEndpointConfigurationFactory
    {
        private readonly IConfigurationHelper configHelper;

        public EmploymentVerificationEndpointConfigurationFactory(IConfigurationHelper configHelper)
        {
            this.configHelper = configHelper ?? throw new ArgumentNullException(nameof(configHelper));
        }

        public EndpointConfiguration Create()
        {
            var endpointName = configHelper.GetSetting("EvsEndpointName");

            var endpointConfiguration = new EndpointConfiguration(endpointName);

            var conventions = endpointConfiguration.Conventions();

            //conventions.DefiningMessagesAs(type =>
            //    (type.Namespace?.StartsWith("SFA.DAS.EmploymentVerificationService") ?? false)
            //    && (type.Namespace?.Contains(".Messages") ?? false));

            conventions.DefiningCommandsAs(type =>
                type != typeof(VerifyNotEmployed)
                && (type.Namespace?.StartsWith("SFA.DAS.EmploymentVerificationService") ?? false)
                && (type.Namespace?.Contains(".Commands") ?? false));

            conventions.DefiningEventsAs(type =>
                type == typeof(VerifyNotEmployed)
                || ((type.Namespace?.StartsWith("SFA.DAS.EmploymentVerificationService") ?? false)
                    && (type.Namespace?.Contains(".Events") ?? false)));

            endpointConfiguration.UseSerialization<NewtonsoftJsonSerializer>();

            var transport = endpointConfiguration.UseTransport<AzureServiceBusTransport>();

            transport.ConnectionString(
                configHelper.GetConnectionString("DASServiceBusConnectionString"));

            endpointConfiguration.SendOnly();

            return endpointConfiguration;
        }
    }
}