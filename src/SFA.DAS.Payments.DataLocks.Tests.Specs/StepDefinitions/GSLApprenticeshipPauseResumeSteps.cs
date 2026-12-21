using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestPlatform.CommunicationUtilities;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.CommitmentsV2.Types;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.EarningEvents.Messages.Events;
using SFA.DAS.Payments.Messages.Common.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;
using SFA.DAS.Payments.Model.Core.OnProgramme;
using System.Collections.ObjectModel;
using System.Data.SqlTypes;
using System.Globalization;
using UUIDNext;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public sealed class GSLApprenticeshipPauseResumeSteps
    {
        private const string ApprenticeshipModelKey = nameof(ApprenticeshipModel);
        private const string GSLApprenticeshipEarningsEventKey = nameof(GSLApprenticeshipEarningsEvent);

        private readonly ScenarioContext scenarioContext;
        private readonly TestSession testSession;

        public GSLApprenticeshipPauseResumeSteps(
            ScenarioContext scenarioContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.testSession = testSession;
        }

        [BeforeScenario]
        public void BeforeScenario()
        {
            EarningFailedDataLockMatchingHandler.ReceivedEvents.Clear();
            PayableEarningEventHandler.ReceivedEvents.Clear();
        }

        [AfterScenario]
        public async Task CleanUpApprenticeshipAsync()
        {
            var apprenticeship = scenarioContext.Get<ApprenticeshipModel>(ApprenticeshipModelKey);

            await testSession.DataContext.ClearApprenticeshipPauseAsync(apprenticeship.Id);
            await testSession.DataContext.ClearApprenticeshipAsync(apprenticeship.Id);
        }

        [Given("GSL Apprenticeship earnings are received from the AS Earnings Calc")]
        public async Task GivenGSLApprenticeshipEarningsAreReceivedFromTheASEarningsCalcAsync()
        {
            var earningsEvent = await CreateGSLApprenticeshipEarningsEventAsync();
            scenarioContext.Set(earningsEvent, GSLApprenticeshipEarningsEventKey);
        }

        [When("the earnings are processed")]
        public async Task WhenTheEarningsAreProcessedAsync()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);
            await testSession.PV2MessageContext.Send(earningsEvent);
        }

        [Then("they are passed through the Payments Data-Locks Service for validation")]
        public async Task ThenTheyArePassedThroughThePaymentsDataLocksServiceForValidationAsync()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);

            await testSession.WaitForIt(
                () =>
                    PayableEarningEventHandler.GetEvents(earningsEvent.EventId).Any(),
                $"No Data-Locks output was published for earning event {earningsEvent.EventId}.");
        }

        [Then("they are processed using the existing Data-Locks validation flow")]
        public void ThenTheyAreProcessedUsingTheExistingDataLocksValidationFlowAsync()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);

            var message = PayableEarningEventHandler
                .GetEvents(earningsEvent.EventId)
                .SingleOrDefault();

            message.Should().NotBeNull();

            var periods = message!.OnProgrammeEarnings
                .SelectMany(x => x.Periods)
                .ToList();

            periods.Should().ContainSingle();

            periods.Should().OnlyContain(
                x => x.DataLockFailures == null ||
                     !x.DataLockFailures.Any());
        }

        // AC02 – Apply Pause status to GSL Apprenticeship earnings

        [Given("GSL Apprenticeship earnings are being processed")]
        public async Task GivenGSLApprenticeshipEarningsAreBeingProcessed()
        {
            var earningsEvent = await CreateGSLApprenticeshipEarningsEventAsync();
            scenarioContext.Set(earningsEvent, GSLApprenticeshipEarningsEventKey);
        }

        [Given("the training is currently paused")]
        public async Task GivenTheTrainingIsCurrentlyPausedAsync()
        {
            var apprenticeship = scenarioContext.Get<ApprenticeshipModel>(ApprenticeshipModelKey);

            await testSession.DASMessageContext.Send(new ApprenticeshipPausedEvent
            {
                ApprenticeshipId = apprenticeship.Id,
                PausedOn = apprenticeship.EstimatedStartDate.AddDays(1)
            });

            await testSession.WaitForIt(
                () => testSession.DataContext.Apprenticeship
                    .AsNoTracking()
                    .Any(x => x.Id == apprenticeship.Id &&
                              x.Status == Payments.Model.Core.Entities.ApprenticeshipStatus.Paused),
                $"Apprenticeship {apprenticeship.Id} was not paused.");

            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(
                GSLApprenticeshipEarningsEventKey);

            await testSession.PV2MessageContext.Send(earningsEvent);
        }

        [When("the earnings are validated by the Payments Data-Locks Service")]
        public async Task WhenTheEarningsAreValidated()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);

            await testSession.WaitForIt(
                () => EarningFailedDataLockMatchingHandler.ReceivedEvents.Any(
                    x => x.EarningEventId == earningsEvent.EventId),
                $"No non-payable event published for {earningsEvent.EventId}.");
        }

        [Then("the applicable on-programme earnings are not added to Payable Earnings")]
        public void ThenTheApplicableOnProgrammeEarningsAreNotAddedToPayableEarnings()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);

            var payableEvents = PayableEarningEventHandler.ReceivedEvents
                .Where(x => x.EarningEventId == earningsEvent.EventId)
                .ToList();

            var payablePeriods = payableEvents
                .SelectMany(x => x.OnProgrammeEarnings)
                .SelectMany(x => x.Periods)
                .ToList();

            payablePeriods.Should().NotContain(
                x => x.Period == 4);
        }

        [Then("the paused earnings are added to Non-Payable Earnings")]
        public void ThenThePausedEarningsAreAddedToNonPayableEarnings()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);

            var failedEvent = EarningFailedDataLockMatchingHandler.ReceivedEvents
                .Single(x => x.EarningEventId == earningsEvent.EventId);

            failedEvent.OnProgrammeEarnings.Should().NotBeNullOrEmpty();

            var periods = failedEvent.OnProgrammeEarnings
                .SelectMany(x => x.Periods)
                .ToList();

            periods.Should().ContainSingle();

            periods.Single().Period.Should().Be(4);

            periods.Should().OnlyContain(
                x => x.DataLockFailures != null &&
                     x.DataLockFailures.Any());
        }

        [Given("training has been resumed following a previous pause")]
        public async Task GivenTrainingHasBeenResumedFollowingAPreviousPauseAsync()
        {
            var earningsEvent = await CreateGSLApprenticeshipEarningsEventAsync();
            var apprenticeship = scenarioContext.Get<ApprenticeshipModel>(ApprenticeshipModelKey);

            var pausedOn = apprenticeship.EstimatedStartDate.AddDays(1);
            var resumedOn = pausedOn.AddDays(1);

            await testSession.DASMessageContext.Send(new ApprenticeshipPausedEvent
            {
                ApprenticeshipId = apprenticeship.Id,
                PausedOn = pausedOn
            });

            await testSession.WaitForIt(
                () => testSession.DataContext.Apprenticeship
                    .AsNoTracking()
                    .Any(x => x.Id == apprenticeship.Id &&
                              x.Status == Payments.Model.Core.Entities.ApprenticeshipStatus.Paused),
                $"Apprenticeship {apprenticeship.Id} was not paused.");

            await testSession.DASMessageContext.Send(new ApprenticeshipResumedEvent
            {
                ApprenticeshipId = apprenticeship.Id,
                ResumedOn = resumedOn
            });

            await testSession.WaitForIt(
                () => testSession.DataContext.Apprenticeship
                    .AsNoTracking()
                    .Any(x => x.Id == apprenticeship.Id &&
                              x.Status == Payments.Model.Core.Entities.ApprenticeshipStatus.Active),
                $"Apprenticeship {apprenticeship.Id} was not resumed.");

            scenarioContext.Set(earningsEvent, GSLApprenticeshipEarningsEventKey);
        }

        [When("subsequent GSL Apprenticeship earnings are processed")]
        public async Task WhenSubsequentGSLApprenticeshipEarningsAreProcessedAsync()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);

            await testSession.PV2MessageContext.Send(earningsEvent);
        }

        [Then("the pause status no longer prevents eligible earnings from being added to Payable Earnings")]
        public async Task ThenThePauseStatusNoLongerPreventsEligibleEarningsFromBeingAddedToPayableEarningsAsync()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>(GSLApprenticeshipEarningsEventKey);

            await testSession.WaitForIt(
                () => PayableEarningEventHandler.GetEvents(earningsEvent.EventId).Any(),
                $"No payable event was published for earning event {earningsEvent.EventId}.");

            var payableEvent = PayableEarningEventHandler.GetEvents(earningsEvent.EventId)
                .Single();

            var periods = payableEvent.OnProgrammeEarnings
                .SelectMany(x => x.Periods)
                .ToList();

            periods.Should().ContainSingle(x => x.Period == 4);
            periods.Should().OnlyContain(
                x => x.DataLockFailures == null || !x.DataLockFailures.Any());
        }

        private async Task<GSLApprenticeshipEarningsEvent> CreateGSLApprenticeshipEarningsEventAsync()
        {
            var apprenticeshipId = testSession.GenerateId(int.MaxValue - 1) + 1;
            var uln = 1_000_000_000L + testSession.GenerateId(int.MaxValue - 1) + 1;

            const long ukprn = 10005077;
            const long accountId = 30060;
            const decimal agreedPrice = 12000m;

            var startDate = new DateTime(2026, 11, 1);
            var endDate = new DateTime(2028, 5, 1);

            const string priceEpisodeIdentifier = "25-91-01/11/2026";
            const string fundingLineType =
                "16-18 Apprenticeship (Employer on App Service)";

            // Apprenticeship database record
            var apprenticeship = new ApprenticeshipModel
            {
                Id = apprenticeshipId,
                AccountId = accountId,
                AgreementId = "AG1234",
                AgreedOnDate = new DateTime(2026, 10, 1),

                Uln = uln,
                Ukprn = ukprn,

                EstimatedStartDate = startDate,
                EstimatedEndDate = endDate,

                ProgrammeType = 25,
                StandardCode = 91,
                FrameworkCode = 0,
                PathwayCode = 0,
                CourseCode = "91",

                Status =
                    Payments.Model.Core.Entities.ApprenticeshipStatus.Active,

                IsLevyPayer = true,

                ApprenticeshipEmployerType =
                    Payments.Model.Core.Entities.ApprenticeshipEmployerType.Levy,

                LearningType =
                    Payments.Model.Core.Entities.LearningType.Apprenticeship,

                CourseType = CourseType.Apprenticeship
            };

            await testSession.DataContext
                .AddApprenticeshipAsync(apprenticeship);

            // Apprenticeship price episode
            var apprenticeshipPriceEpisode = new ApprenticeshipPriceEpisodeModel
            {
                ApprenticeshipId = apprenticeshipId,
                StartDate = startDate,
                EndDate = endDate,
                Cost = agreedPrice,
                Removed = false
            };

            await testSession.DataContext.AddApprenticeshipPriceEpisodeAsync(apprenticeshipPriceEpisode);

            scenarioContext.Set(apprenticeship, ApprenticeshipModelKey);

            // GSL Apprenticeship earnings event
            return new GSLApprenticeshipEarningsEvent
            {
                JobId = testSession.JobId,
                EventId = Guid.NewGuid(),
                ExternalEarningsId = Guid.NewGuid(),
                EventTime = DateTimeOffset.UtcNow,

                Ukprn = ukprn,

                ContractType = ContractType.Act1,

                FundingPlatformType = FundingPlatformType.DigitalApprenticeshipService,

                AgreementId = apprenticeship.AgreementId,

                IlrSubmissionDateTime = SqlDateTime.MinValue.Value,

                StartDate = startDate,
                AgeAtStartOfLearning = 18,

                Learner = new Learner
                {
                    ReferenceNumber = "LEARNER-001",
                    Uln = uln
                },

                LearningAim = new LearningAim
                {
                    Reference = "ZPROG001",
                    ProgrammeType = 25,
                    StandardCode = 91,
                    CourseCode = "91",

                    FrameworkCode = 0,
                    PathwayCode = 0,

                    FundingLineType = fundingLineType,

                    SequenceNumber = 1,
                    StartDate = startDate,

                    LearningType =
                        Payments.Model.Core.Entities.LearningType.Apprenticeship
                },

                CollectionPeriod = new CollectionPeriod
                {
                    AcademicYear = 2627,
                    Period = 4
                },

                PriceEpisodes = new List<Payments.Model.Core.PriceEpisode>
                {
                    new()
                    {
                        Identifier = priceEpisodeIdentifier,

                        AgreedPrice = agreedPrice,

                        StartDate = startDate,
                        EffectiveTotalNegotiatedPriceStartDate = startDate,
                        CourseStartDate = startDate,

                        PlannedEndDate = endDate,
                        ActualEndDate = null,

                        NumberOfInstalments = 12,
                        InstalmentAmount = 800m,
                        CompletionAmount = 2400m,

                        Completed = false,
                        FundingLineType = fundingLineType
                    }
                },

                OnProgrammeEarnings = new List<OnProgrammeEarning>
                {
                    new()
                    {
                        Type = OnProgrammeEarningType.Learning,

                        Periods = new ReadOnlyCollection<EarningPeriod>(
                            new List<EarningPeriod>
                            {
                                new()
                                {
                                    PriceEpisodeIdentifier =
                                        priceEpisodeIdentifier,

                                    Period = 4,
                                    Amount = 800m,

                                    AccountId = accountId,
                                    ApprenticeshipId = apprenticeshipId,

                                    ApprenticeshipEmployerType =
                                        Payments.Model.Core.Entities
                                            .ApprenticeshipEmployerType.Levy,

                                    SfaContributionPercentage = 1m,

                                    TransferSenderAccountId = null
                                }
                            })
                    }
                },

                IncentiveEarnings = new List<IncentiveEarning>()
            };
        }
    }
}