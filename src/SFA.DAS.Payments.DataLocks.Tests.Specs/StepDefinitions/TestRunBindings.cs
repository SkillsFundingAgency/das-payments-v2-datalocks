using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Configuration;
using Reqnroll;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.Payments.Messages.Common;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public class TestRunBindings
    {
        public static IEndpointInstance DASEndpoint { get; private set; }
        public static IEndpointInstance PaymentsEndpoint { get; private set; }
        public static IConfiguration Config { get; private set; }

        private const string TestEndpointName = "sfa-das-evs-verify-not-employed";
        private const string DasTopicName = "bundle-1";
        private const string VerifyNotEmployedRuleName = "VerifyNotEmployed";
        private const string VerifyNotEmployedRuleFilter =
            "[NServiceBus.EnclosedMessageTypes] LIKE '%SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands.VerifyNotEmployed%'";

        [BeforeTestRun]
        public static async Task SetUpMessaging()
        {
            Config = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(), "appSettings.json"))
                .AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(), "appSettings.development.json"), true)
                .Build();

            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

            DASEndpoint = await CreateEndpoint("DASServiceBusConnectionString");
            await EnsureVerifyNotEmployedRule();
            if (!string.IsNullOrWhiteSpace(Config.GetConnectionString("ServiceBusConnectionString")))
            {
                PaymentsEndpoint = await CreateEndpoint("ServiceBusConnectionString", sendOnly: true);
            }
        }

        private static async Task EnsureVerifyNotEmployedRule()
        {
            var admin = new ServiceBusAdministrationClient(Config.GetConnectionString("DASServiceBusConnectionString"));

            try
            {
                var exists = await admin.RuleExistsAsync(DasTopicName, TestEndpointName, VerifyNotEmployedRuleName);
                if (exists.Value)
                {
                    return;
                }

                await admin.CreateRuleAsync(
                    DasTopicName,
                    TestEndpointName,
                    new CreateRuleOptions(VerifyNotEmployedRuleName, new SqlRuleFilter(VerifyNotEmployedRuleFilter)));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Could not ensure rule '{VerifyNotEmployedRuleName}' on subscription '{TestEndpointName}' of topic '{DasTopicName}'. " +
                    "The DASServiceBusConnectionString needs Manage rights.", ex);
            }
        }

        public static async Task<IEndpointInstance> CreateEndpoint(string connectionName, bool sendOnly = false)
        {
            var connectionString = Config.GetConnectionString(connectionName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Connection string '{connectionName}' is missing from configuration.");
            }

            var endpointConfig = new EndpointConfiguration(TestEndpointName);

            var conventions = endpointConfig.Conventions();
            conventions.DefiningMessagesAs(type => type.IsMessage());
            conventions.DefiningEventsAs(type => type == typeof(VerifyNotEmployed));

            endpointConfig.UseSerialization<NewtonsoftJsonSerializer>();

            if (sendOnly)
            {
                endpointConfig.SendOnly();
            }

            Console.WriteLine($"Using connection string configuration: {connectionName}");

            var transport = new AzureServiceBusTransport(connectionString)
            {
                UseWebSockets = Config["UseWebSockets"]?.ToLower() == "true"
            };

            endpointConfig.UseTransport(transport);
            endpointConfig.EnableInstallers();

            var startable = await Endpoint.Create(endpointConfig);
            return await startable.Start();
        }
    }
}