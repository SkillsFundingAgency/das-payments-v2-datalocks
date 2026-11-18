using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.CommitmentsV2.Types;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.Model.Core.Entities;
using System.Globalization;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public sealed class StepDefinitions
    {
        private const string ApprenticeshipCreatedEventKey = nameof(ApprenticeshipCreatedEvent);
        private const string VerifyNotEmployedCompletedKey = nameof(VerifyNotEmployedCompleted);
        private const string VerifyNotEmployedFailedKey = nameof(VerifyNotEmployedFailed);

        private readonly ScenarioContext scenarioContext;
        private readonly MessagingContext messagingContext;
        private readonly TestSession testSession;

        public StepDefinitions(
            ScenarioContext scenarioContext,
            MessagingContext messagingContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.messagingContext = messagingContext;
            this.testSession = testSession;
        }

        [BeforeScenario]
        public void BeforeScenario()
        {
            VerifyNotEmployedHandler.ReceivedMessages.Clear();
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
        }

        [Given("a new apprenticeship has been approved")]
        public void GivenANewApprenticeshipHasBeenApproved()
        {
            var message = new ApprenticeshipCreatedEvent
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

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the employer is non levy")]
        public void WhenTheEmployerIsNonLevy()
        {
            var message = GetCreatedEvent();

            message.ApprenticeshipEmployerTypeOnApproval = CommitmentsV2.Types.ApprenticeshipEmployerType.NonLevy;

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the learning start date is on or after {int}nd Oct {int}")]
        public void WhenTheLearningStartDateIsOnOrAfterNdOct(int day, int year)
        {
            var message = GetCreatedEvent();

            message.StartDate = new DateTime(year, 10, day);

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the learning start date is on {int}st Oct {int}")]
        public void GivenTheLearningStartDateIsOnStOct(int day, int year)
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

        [When("the payments service receives the ApprenticeshipCreated message")]
        public async Task WhenThePaymentsServiceReceivesTheApprenticeshipCreatedMessage()
        {
            var message = GetCreatedEvent();
            await testSession.DASMessageContext.Send(message);
        }

        [Then(@"the payments service creates and publishes a VerifyNotEmployed request with the following details mapped from the incoming message")]
        public async Task ThenThePaymentsServiceCreatesAndPublishesAVerifyNotEmployedRequestAsync(Table table)
        {
            var apprenticeship = GetCreatedEvent();

            await testSession.WaitForIt(
                () => VerifyNotEmployedHandler.GetMessages(apprenticeship.ApprenticeshipId)
                    .Any(), "VerifyNotEmployed message was not received");

            var message = GetPublishedRequest(apprenticeship.ApprenticeshipId);

            foreach (var row in table.Rows)
            {
                var field = row["Outgoing VerifyNotEmployed command"];
                var expected = row["Maps from incoming ApprenticeshipCreatedEvent"];

                switch (field)
                {
                    case "ULN":
                        message.ULN.Should().Be(long.Parse(apprenticeship.Uln));
                        break;

                    case "ApprenticeshipId":
                        message.ApprenticeshipId.Should().Be(apprenticeship.ApprenticeshipId);
                        break;

                    case "EmployerAccountIdentifier":
                        message.EmployerAccountIdentifier.Should().Be(apprenticeship.AccountId);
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

                            message.StartDate.Should().Be(expectedDate);
                            break;
                        }

                    case "DurationInDays":
                        message.DurationInDays.Should().Be(int.Parse(expected));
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
            var request = GetPublishedRequest(apprenticeship.ApprenticeshipId);

            var expectedStatus = ParseStatus(status);

            await WaitForVerificationStatus(apprenticeship.ApprenticeshipId, request.CorrelationId, expectedStatus);

            var verification = await GetVerificationRecord(apprenticeship.ApprenticeshipId, request.CorrelationId);

            verification.Should().NotBeNull();
            verification!.PreEmploymentStatus.Should().Be((byte)expectedStatus);
        }

        [Given("a VerifyNotEmployed request has been published")]
        public async Task GivenAVerifyNotEmployedRequestHasBeenPublishedAsync()
        {
            await PublishVerifyNotEmployedRequest(new DateTime(2026, 10, 2));
        }

        [When("the payments service receives a VerifyNotEmployedCompleted message")]
        public void WhenThePaymentsServiceReceivesAVerifyNotEmployedCompletedMessage()
        {
            var apprenticeship = GetCreatedEvent();

            var request = GetPublishedRequest(apprenticeship.ApprenticeshipId);

            var message = new VerifyNotEmployedCompleted
            {
                ApprenticeshipId = apprenticeship.ApprenticeshipId,
                CorrelationId = request.CorrelationId
            };

            scenarioContext.Set(message, VerifyNotEmployedCompletedKey);
        }

        [When("the payments service receives a VerifyNotEmployedFailed message")]
        public async Task WhenThePaymentsServiceReceivesAVerifyNotEmployedFailedMessageAsync()
        {
            var apprenticeship = GetCreatedEvent();

            var request = GetPublishedRequest(apprenticeship.ApprenticeshipId);

            var message = new VerifyNotEmployedFailed
            {
                ApprenticeshipId = apprenticeship.ApprenticeshipId,
                CorrelationId = request.CorrelationId,
                ULN = long.Parse(apprenticeship.Uln),
                EmployerAccountIdentifier = apprenticeship.AccountId                
            };

            scenarioContext.Set(message, VerifyNotEmployedFailedKey);

            await testSession.DASMessageContext.Send(message);
        }

        [Given(@"result contains NotEmployed=(.*)")]
        [When(@"result contains NotEmployed=(.*)")]
        public async Task GivenResultContainsNotEmployedAsync(
            bool notEmployed)
        {
            var message = GetCompletedEvent();

            message.NotEmployed = notEmployed;

            scenarioContext.Set(message, VerifyNotEmployedCompletedKey);

            await testSession.DASMessageContext.Send(message);
        }

        [When("the response is matched to the stored request")]
        public void WhenTheResponseIsMatchedToTheStoredRequest()
        {
            // Intentional no-op.
        }

        [Then(@"the stored request is updated with Pre-Employment Status set to ""(.*)""")]
        public async Task ThenTheStoredRequestIsUpdatedWithPreEmploymentStatusSetTo(string status)
        {
            var completedMessage = GetCompletedEvent();

            var expectedStatus = ParseStatus(status);

            var apprenticeshipId = completedMessage.ApprenticeshipId
                                   ?? throw new InvalidOperationException(
                                       "VerifyNotEmployedCompleted must include an ApprenticeshipId.");

            await WaitForVerificationStatus(apprenticeshipId, completedMessage.CorrelationId, expectedStatus);

            var verification = await GetVerificationRecord(apprenticeshipId, completedMessage.CorrelationId);

            verification.Should().NotBeNull();

            verification!.PreEmploymentStatus.Should().Be((byte)expectedStatus);
        }

        [Then("the stored request is updated with Pre-Employment Status set to Failed")]
        public async Task ThenTheStoredRequestIsUpdatedWithPre_EmploymentStatusSetToFailedAsync()
        {
            var completedMessage = GetFailedEvent();

            var expectedStatus = EmploymentValidationStatus.Failed;

            var apprenticeshipId = completedMessage.ApprenticeshipId
                                   ?? throw new InvalidOperationException(
                                       "VerifyNotEmployedCompleted must include an ApprenticeshipId.");

            await WaitForVerificationStatus(apprenticeshipId, completedMessage.CorrelationId, expectedStatus);

            var verification = await GetVerificationRecord(apprenticeshipId, completedMessage.CorrelationId);

            verification.Should().NotBeNull();

            verification!.PreEmploymentStatus.Should().Be((byte)expectedStatus);
        }


        private async Task PublishVerifyNotEmployedRequest(
            DateTime learningStartDate)
        {
            GivenANewApprenticeshipHasBeenApproved();

            WhenTheEmployerIsNonLevy();

            var apprenticeship = GetCreatedEvent();

            apprenticeship.StartDate = learningStartDate;

            WhenTheLearnerIsAgedUnderAtTheLearningStartDate(25);

            await WhenThePaymentsServiceReceivesTheApprenticeshipCreatedMessage();

            await testSession.WaitForIt(
                () => VerifyNotEmployedHandler.GetMessages(apprenticeship.ApprenticeshipId)
                    .Any(), "VerifyNotEmployed message was not received");
        }

        private VerifyNotEmployed GetPublishedRequest(
            long apprenticeshipId)
        {
            return VerifyNotEmployedHandler.GetMessages(apprenticeshipId).Single();
        }

        private async Task<ApprenticeshipEmploymentVerificationModel?> GetVerificationRecord(
            long apprenticeshipId,
            Guid correlationId)
        {
            return await testSession.DataContext
                .ApprenticeshipEmploymentVerification
                .AsNoTracking()
                .SingleOrDefaultAsync(x =>
                    x.ApprenticeshipId == apprenticeshipId &&
                    x.PreEmploymentCorrelationId == correlationId);
        }

        private async Task WaitForVerificationStatus(
            long apprenticeshipId,
            Guid correlationId,
            EmploymentValidationStatus status)
        {
            await testSession.WaitForIt(
                async () =>
                {
                    var verification =
                        await GetVerificationRecord(
                            apprenticeshipId,
                            correlationId);

                    return verification?.PreEmploymentStatus ==
                           (byte)status;
                },
                $"Employment verification record was not updated to {status}");
        }

        private static EmploymentValidationStatus ParseStatus(
            string status)
        {
            return Enum.Parse<EmploymentValidationStatus>(status, true);
        }

        private ApprenticeshipCreatedEvent GetCreatedEvent()
        {
            return scenarioContext.Get<ApprenticeshipCreatedEvent>(ApprenticeshipCreatedEventKey);
        }

        private VerifyNotEmployedCompleted GetCompletedEvent()
        {
            return scenarioContext.Get<VerifyNotEmployedCompleted>(VerifyNotEmployedCompletedKey);
        }

        private VerifyNotEmployedFailed GetFailedEvent()
        {
            return scenarioContext.Get<VerifyNotEmployedFailed>(VerifyNotEmployedFailedKey);
        }
    }
}