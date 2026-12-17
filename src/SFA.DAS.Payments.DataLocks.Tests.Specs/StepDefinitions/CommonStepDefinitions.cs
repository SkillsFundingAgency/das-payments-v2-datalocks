using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.CommitmentsV2.Types;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.Model.Core.Entities;
using System.Globalization;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public sealed class CommonStepDefinitions
    {
        private const string ApprenticeshipCreatedEventKey = nameof(ApprenticeshipCreatedEvent);

        private readonly ScenarioContext scenarioContext;
        private readonly TestSession testSession;

        public CommonStepDefinitions(
            ScenarioContext scenarioContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.testSession = testSession;
        }

        public static ApprenticeshipCreatedEvent CreateApprovedApprenticeship(TestSession testSession)
        {
            return new ApprenticeshipCreatedEvent
            {
                ApprenticeshipId = testSession.GenerateId(int.MaxValue - 1) + 1,
                StandardUId = "ST0116_1.2",
                TrainingCourseVersion = "1.2",
                TrainingCourseOption = "",
                AgreedOn = new DateTime(2026, 10, 12, 9, 41, 27, DateTimeKind.Utc),
                CreatedOn = new DateTime(2026, 10, 12, 9, 41, 27, DateTimeKind.Utc),
                Uln = "1234567890",
                ProviderId = 10005077,
                AccountId = 30060,
                AccountLegalEntityId = 2818,
                AccountLegalEntityPublicHashedId = "XEGE5X",
                LegalEntityName = "Example Manufacturing Ltd",
                StartDate = new DateTime(2026, 11, 1),
                EndDate = new DateTime(2028, 5, 1),
                PriceEpisodes =
                [
                    new PriceEpisode
                    {
                        FromDate = new DateTime(2026, 11, 1),
                        ToDate = null,
                        Cost = 12000m,
                        TrainingPrice = 10500m,
                        EndPointAssessmentPrice = 1500m
                    }
                ],
                TrainingType = (ProgrammeType)0,
                DeliveryModel = DeliveryModel.Regular,
                TrainingCode = "91",
                TransferSenderId = null,
                ApprenticeshipEmployerTypeOnApproval =
                    CommitmentsV2.Types.ApprenticeshipEmployerType.NonLevy,
                ContinuationOfId = 1755210,
                DateOfBirth = new DateTime(2004, 3, 15),
                ActualStartDate = null,
                FirstName = "Alex",
                LastName = "Example",
                ApprenticeshipHashedId = "V7NM8R",
                LearnerDataId = 48211,
                LearningType = SFA.DAS.Common.Domain.Types.LearningType.Apprenticeship
            };
        }

        [BeforeScenario]
        public void BeforeScenario()
        {
            VerifyNotEmployedHandler.ReceivedMessages.Clear();
            VerifyEmployedHandler.ReceivedMessages.Clear();
        }

        [AfterScenario]
        public async Task CleanUpEmploymentVerification()
        {
            if (!scenarioContext.ContainsKey(ApprenticeshipCreatedEventKey))
            {
                return;
            }

            var apprenticeship = GetCreatedEvent();

            await testSession.DataContext
                .ClearApprenticeshipEmploymentVerificationAsync(apprenticeship.ApprenticeshipId);

            await testSession.DataContext
                .ClearApprenticeshipAsync(apprenticeship.ApprenticeshipId);
        }

        [Given("the employer is non levy")]
        public void WhenTheEmployerIsNonLevy()
        {
            var message = GetCreatedEvent();

            message.ApprenticeshipEmployerTypeOnApproval = CommitmentsV2.Types.ApprenticeshipEmployerType.NonLevy;

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the employer is levy")]
        public void WhenTheEmployerIsLevy()
        {
            var message = GetCreatedEvent();

            message.ApprenticeshipEmployerTypeOnApproval = CommitmentsV2.Types.ApprenticeshipEmployerType.Levy;

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the learning start date is on {int} Oct {int}")]
        public void WhenTheLearningStartDateIsOnOrAfterNdOct(int day, int year)
        {
            var message = GetCreatedEvent();

            message.StartDate = new DateTime(year, 10, day);

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the learner is aged under {int} at the learning start date")]
        public void WhenTheLearnerIsAgedUnderAtTheLearningStartDate(int age)
        {
            var message = GetCreatedEvent();

            message.DateOfBirth = message.StartDate.AddYears(-age).AddDays(1);

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Then(@"the payments service creates and publishes a VerifyNotEmployed request with the following details mapped from the incoming message")]
        public async Task ThenThePaymentsServiceCreatesAndPublishesAVerifyNotEmployedRequestAsync(Table table)
        {
            var apprenticeship = GetCreatedEvent();
            VerifyNotEmployed? message = null;

            await testSession.WaitForIt(
                () =>
                {
                    message = VerifyNotEmployedHandler
                        .GetMessages(apprenticeship.ApprenticeshipId)
                        .SingleOrDefault();

                    return message != null;
                },
                "VerifyNotEmployed message was not received");

            foreach (var row in table.Rows)
            {
                var field = row["Outgoing VerifyNotEmployed command"];
                var expected = row["Maps from incoming ApprenticeshipCreatedEvent"];

                switch (field)
                {
                    case "ULN":
                        message?.ULN.Should().Be(long.Parse(apprenticeship.Uln));
                        break;

                    case "ApprenticeshipId":
                        message?.ApprenticeshipId.Should().Be(apprenticeship.ApprenticeshipId);
                        break;

                    case "EmployerAccountIdentifier":
                        message?.EmployerAccountIdentifier.Should().Be(apprenticeship.AccountId);
                        break;

                    case "StartDate":
                        {
                            var expectedDate = expected switch
                            {
                                "Learning Start date - 150 days"
                                    => apprenticeship.StartDate.Date.AddDays(-150),

                                _ => DateTime.ParseExact(
                                    expected,
                                    "dd/MM/yyyy",
                                    CultureInfo.InvariantCulture)
                            };

                            message?.StartDate.Should().Be(expectedDate);
                            break;
                        }

                    case "DurationInDays":
                        message?.DurationInDays.Should().Be(int.Parse(expected));
                        break;

                    default:
                        throw new ArgumentException($"Unsupported field '{field}'");
                }
            }
        }

        [Then("the payments service stores the request details with a status of {string}")]
        public async Task ThenThePaymentsServiceStoresTheRequestDetailsWithAStatusOf(string status)
        {
            var apprenticeship = GetCreatedEvent();
            var message = VerifyNotEmployedHandler.GetMessages(apprenticeship.ApprenticeshipId).Single();

            var expectedStatus = Enum.Parse<EmploymentValidationStatus>(status, true);

            ApprenticeshipEmploymentVerificationModel? record = null;

            await testSession.WaitForIt(
                async () =>
                {
                    record = await testSession.DataContext
                        .ApprenticeshipEmploymentVerification
                        .AsNoTracking()
                        .SingleOrDefaultAsync(x =>
                            x.ApprenticeshipId == apprenticeship.ApprenticeshipId &&
                            x.PreEmploymentCorrelationId == message.CorrelationId);

                    return record?.PreEmploymentStatus == (byte)expectedStatus;
                },
                $"Employment verification record was not updated to {expectedStatus}");

            record.Should().NotBeNull();
            record!.PreEmploymentStatus.Should().Be((byte)expectedStatus);
        }

        private ApprenticeshipCreatedEvent GetCreatedEvent()
        {
            return scenarioContext.Get<ApprenticeshipCreatedEvent>(ApprenticeshipCreatedEventKey);
        }
    }
}
