using Microsoft.Extensions.Configuration;
using Reqnroll;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.Messages.Common;
using System.Security.Cryptography;
using System.Text;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public class TestRunBindings
    {
        public static IEndpointInstance PV2Endpoint { get; private set; }
        public static IEndpointInstance DASEndpoint { get; private set; }
        public static IConfiguration Config { get; private set; }
        private static string TestEndpointName => Config["TestEndpointName"]
                                                  ?? throw new InvalidOperationException(
                                                      "TestEndpointName is missing from configuration.");

        [BeforeTestRun]
        public static async Task SetUpMessaging()
        {
            Config = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(), "appSettings.json"))
                .AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(), "appSettings.development.json"), true)
                .Build();

            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

            DASEndpoint = await CreateEndpoint("DASServiceBusConnectionString");
            PV2Endpoint = await CreateEndpoint("ServiceBusConnectionString", sendOnly: false,
                        eventsToSubscribeTo: new[]
                        {
                            typeof(EarningFailedDataLockMatching),
                            typeof(PayableEarningEvent)
                        });
        }

        public static async Task<IEndpointInstance> CreateEndpoint(string connectionName, bool sendOnly = false, Type[]? eventsToSubscribeTo = null)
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

            endpointConfig.UseSerialization<NewtonsoftJsonSerializer>();

            if (sendOnly)
            {
                endpointConfig.SendOnly();
            }

            var transport = new AzureServiceBusTransport(connectionString)
            {
                UseWebSockets = Config["UseWebSockets"]?.ToLower() == "true",
                SubscriptionRuleNamingConvention = ShortRuleName
            };

            endpointConfig.UseTransport(transport);
            endpointConfig.EnableInstallers();

            var startable = await Endpoint.Create(endpointConfig);
            var endpoint = await startable.Start();

            if (!sendOnly && eventsToSubscribeTo != null)
            {
                foreach (var eventToSubscribeTo in eventsToSubscribeTo)
                {
                    await endpoint.Subscribe(eventToSubscribeTo);
                }
            }

            return endpoint;
        }

        private static string ShortRuleName(Type type)
        {
            var name = type.FullName;

            if (name.Length <= 50)
                return name;

            using var md5 = MD5.Create();
            var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(name));

            return new Guid(bytes).ToString(); // 36 chars
        }
    }
}