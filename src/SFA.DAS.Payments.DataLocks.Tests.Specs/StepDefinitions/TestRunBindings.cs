using Microsoft.Extensions.Configuration;
using Reqnroll;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.Messages.Common;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public class TestRunBindings
    {
        public static IEndpointInstance DASEndpoint { get; private set; }
        public static IEndpointInstance PaymentsEndpoint { get; private set; }
        public static IConfiguration Config { get; private set; }

        private const string DasTestEndpointName = "sfa-das-evs-verify-not-employed";
        private const string PaymentsTestEndpointName = "sfa-das-datalocks-specs-payable-earnings";

        [BeforeTestRun]
        public static async Task SetUpMessaging()
        {
            Config = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(), "appSettings.json"))
                .AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(), "appSettings.development.json"), true)
                .Build();

            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

            DASEndpoint = await CreateEndpoint("DASServiceBusConnectionString", DasTestEndpointName,
                typeof(VerifyNotEmployed), typeof(PayableEarningEventHandler));
            if (!string.IsNullOrWhiteSpace(Config.GetConnectionString("ServiceBusConnectionString")))
            {
                PaymentsEndpoint = await CreateEndpoint("ServiceBusConnectionString", PaymentsTestEndpointName,
                    typeof(PayableEarningEvent), typeof(VerifyNotEmployedHandler));
            }
        }

        private static async Task<IEndpointInstance> CreateEndpoint(
            string connectionName, string endpointName, Type receivedEvent, Type excludedHandler)
        {
            var connectionString = Config.GetConnectionString(connectionName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Connection string '{connectionName}' is missing from configuration.");
            }

            var endpointConfig = new EndpointConfiguration(endpointName);
            endpointConfig.AssemblyScanner().ExcludeTypes(excludedHandler);

            var conventions = endpointConfig.Conventions();
            conventions.DefiningMessagesAs(type => type.IsMessage());
            conventions.DefiningEventsAs(type => type == receivedEvent);

            endpointConfig.UseSerialization<NewtonsoftJsonSerializer>();

            Console.WriteLine($"Using connection string configuration: {connectionName}");

            var transport = new AzureServiceBusTransport(connectionString)
            {
                UseWebSockets = Config["UseWebSockets"]?.ToLower() == "true",
                SubscriptionRuleNamingConvention = type => type.Name
            };

            endpointConfig.UseTransport(transport);
            endpointConfig.EnableInstallers();

            var startable = await Endpoint.Create(endpointConfig);
            return await startable.Start();
        }
    }
}