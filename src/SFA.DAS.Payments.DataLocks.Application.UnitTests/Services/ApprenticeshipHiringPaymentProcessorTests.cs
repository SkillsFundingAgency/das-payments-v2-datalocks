using System;
using System.Threading.Tasks;
using AutoMapper;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.Application.Infrastructure.Logging;
using SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging;
using SFA.DAS.Payments.DataLocks.Application.Services;
using SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Application.UnitTests.Services
{
    [TestFixture]
    public class ApprenticeshipHiringPaymentProcessorTests
    {
        private const long TestApprenticeshipId = 123;
        private const long TestUln = 1234567890;
        private const long TestAccountId = 987;
        private const int EligibleAge = 20;
        private static readonly DateTime EligibleLearningStartDate = new DateTime(2026, 10, 2);

        private Mock<IPaymentLogger> logger;
        private Mock<IMapper> mapper;
        private Mock<IApprenticeshipEmploymentVerificationService> employmentVerificationService;
        private Mock<IEmploymentVerificationMessageSender> employmentVerificationRequestService;

        [SetUp]
        public void SetUp()
        {
            logger = new Mock<IPaymentLogger>();
            mapper = new Mock<IMapper>();
            employmentVerificationService = new Mock<IApprenticeshipEmploymentVerificationService>();
            employmentVerificationRequestService = new Mock<IEmploymentVerificationMessageSender>();

            employmentVerificationService
                .Setup(service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()))
                .Returns(Task.CompletedTask);

            employmentVerificationRequestService
                .Setup(sender => sender.Publish(It.IsAny<VerifyNotEmployed>()))
                .Returns(Task.CompletedTask);

            employmentVerificationRequestService
                .Setup(sender => sender.Publish(It.IsAny<VerifyEmployed>()))
                .Returns(Task.CompletedTask);

            SetupMappedModel(isLevyPayer: false);
        }

        [Test]
        public async Task Process_WithNullEvent_ThrowsArgumentNullException()
        {
            Func<Task> action = () => CreateSut().Process(null);

            await action.Should().ThrowAsync<ArgumentNullException>();
        }

        [Test]
        public async Task Process_WithLevyPayer_DoesNotSaveOrPublish()
        {
            var createdEvent = CreateEvent(
                new DateTime(2026, 10, 1),
                new DateTime(2001, 10, 2));

            createdEvent.ApprenticeshipEmployerTypeOnApproval =
                SFA.DAS.CommitmentsV2.Types.ApprenticeshipEmployerType.Levy;

            await CreateSut().Process(createdEvent);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public async Task Process_WithMissingStartDateOrDateOfBirth_DoesNotSaveOrPublish(
            bool missingStartDate,
            bool missingDateOfBirth)
        {
            var createdEvent = CreateEvent(
                missingStartDate ? default : new DateTime(2026, 10, 1),
                missingDateOfBirth ? default : new DateTime(2001, 10, 2));

            await CreateSut().Process(createdEvent);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task Process_WithLearningStartDateBeforeEligibilityDate_DoesNotSaveOrPublish()
        {
            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 9, 30), new DateTime(2001, 10, 2)));

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task Process_WithLearnerAge25OrOlder_DoesNotSaveOrPublish()
        {
            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 10, 1), new DateTime(2001, 10, 1)));

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task Process_ForOctober1_CreatesPendingRecordAndRequestsVerification()
        {
            ApprenticeshipEmploymentVerificationModel pendingModel = null;

            employmentVerificationService
                .Setup(service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()))
                .Callback<ApprenticeshipEmploymentVerificationModel>(model => pendingModel = model)
                .Returns(Task.CompletedTask);

            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 10, 1), new DateTime(2001, 10, 2)));

            pendingModel.Should().NotBeNull();
            pendingModel.ApprenticeshipId.Should().Be(123);
            pendingModel.PreEmploymentStatus.Should().Be((byte)EmploymentValidationStatus.Pending);
            pendingModel.PreEmploymentCorrelationId.Should().NotBeEmpty();
            pendingModel.FirstHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            pendingModel.SecondHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.ApprenticeshipId == 123 &&
                    message.ULN == 456789 &&
                    message.EmployerAccountIdentifier == 987 &&
                    message.StartDate == new DateTime(2026, 5, 1) &&
                    message.DurationInDays == 60 &&
                    message.Reference ==
                        "Apprenticeship Hiring Payment Eligibility Check - ApprenticeshipId:123")),
                Times.Once);
        }

        [Test]
        public async Task Process_ForOtherEligibleStartDate_Uses150DayLookback()
        {
            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 10, 2), new DateTime(2001, 10, 3)));

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.ApprenticeshipId == 123 &&
                    message.ULN == 456789 &&
                    message.EmployerAccountIdentifier == 987 &&
                    message.StartDate == new DateTime(2026, 5, 5) &&
                    message.DurationInDays == 60)),
                Times.Once);
        }

        [TestCase(true, EmploymentValidationStatus.NotEmployed)]
        [TestCase(false, EmploymentValidationStatus.Employed)]
        public async Task Process_UpdatesStatusFromCompletionMessage(
            bool notEmployed,
            EmploymentValidationStatus expectedStatus)
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.SetPreEmploymentStatus(correlationId, 123, expectedStatus))
                .ReturnsAsync(true);

            await CreateSut().ProcessCompleted(new VerifyNotEmployedCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = 123,
                NotEmployed = notEmployed
            });

            employmentVerificationService.Verify(
                service => service.SetPreEmploymentStatus(correlationId, 123, expectedStatus),
                Times.Once);
        }

        [Test]
        public async Task Process_WhenRecordIsNotFound_CompletesWithoutRetrying()
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.SetPreEmploymentStatus(
                    correlationId,
                    123,
                    EmploymentValidationStatus.NotEmployed))
                .ReturnsAsync(false);

            Func<Task> action = () => CreateSut().ProcessCompleted(new VerifyNotEmployedCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = 123,
                NotEmployed = true
            });

            await action.Should().NotThrowAsync();

            employmentVerificationService.Verify(
                service => service.SetPreEmploymentStatus(
                    correlationId,
                    123,
                    EmploymentValidationStatus.NotEmployed),
                Times.Once);
        }

        [Test]
        public async Task Process_WithNullMessage_ThrowsArgumentNullException()
        {
            Func<Task> action = () => CreateSut().Process(null);

            await action.Should().ThrowAsync<ArgumentNullException>();
        }

        [Test]
        public async Task ProcessCompleted_WithNullMessage_ThrowsArgumentNullException()
        {
            Func<Task> action = () => CreateSut().ProcessCompleted(null);

            await action.Should().ThrowAsync<ArgumentNullException>();
        }

        [Test]
        public async Task Process_WhenServiceThrows_RethrowsTheException()
        {
            var correlationId = Guid.NewGuid();
            var expectedException = new InvalidOperationException("Service failure");

            employmentVerificationService
                .Setup(service => service.SetPreEmploymentStatus(
                    correlationId,
                    123,
                    EmploymentValidationStatus.Employed))
                .ThrowsAsync(expectedException);

            Func<Task> action = () => CreateSut().ProcessCompleted(new VerifyNotEmployedCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = 123,
                NotEmployed = false
            });

            var exception = await action.Should().ThrowAsync<InvalidOperationException>();
            exception.Which.Message.Should().Be("Service failure");
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_With_No_Record_Saves_Pending_And_Publishes()
        {
            ApprenticeshipEmploymentVerificationModel savedModel = null;

            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            employmentVerificationService
                .Setup(service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()))
                .Callback<ApprenticeshipEmploymentVerificationModel>(model => savedModel = model)
                .Returns(Task.CompletedTask);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            savedModel.Should().NotBeNull();
            savedModel.ApprenticeshipId.Should().Be(123);
            savedModel.PreEmploymentStatus.Should().Be((byte)EmploymentValidationStatus.Pending);
            savedModel.PreEmploymentCorrelationId.Should().NotBeEmpty();
            savedModel.FirstHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            savedModel.SecondHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.CorrelationId == savedModel.PreEmploymentCorrelationId &&
                    message.ApprenticeshipId == 123 &&
                    message.ULN == 456789 &&
                    message.EmployerAccountIdentifier == 987 &&
                    message.StartDate == new DateTime(2026, 5, 5) &&
                    message.DurationInDays == 60 &&
                    message.Reference ==
                        "Apprenticeship Hiring Payment Eligibility Check - ApprenticeshipId:123")),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_October_1_Uses_Special_Case_Start_Date()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 1), ApprenticeshipEmployerType.NonLevy, 20);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.StartDate == new DateTime(2026, 5, 1))),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_Levy_Employer_Does_Nothing()
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.Levy, 20);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_Learning_Start_Before_October_2026_Does_Nothing()
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 9, 30), ApprenticeshipEmployerType.NonLevy, 20);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [TestCase(25)]
        [TestCase(26)]
        public async Task RequestPreEmploymentCheckFromEarning_For_Learner_Aged_25_Or_Over_Does_Nothing(int age)
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, age);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_Without_Age_At_Start_Of_Learning_Does_Nothing()
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, null);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_Learner_Aged_24_Requests_The_Check()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 24);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message => message.ApprenticeshipId == 123)),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_With_Not_Checked_Record_Resets_It_And_Publishes()
        {
            Guid? resetCorrelationId = null;

            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = 123,
                    PreEmploymentStatus = (byte)EmploymentValidationStatus.NotChecked
                });

            employmentVerificationService
                .Setup(service => service.ResetPreEmployment(123, It.IsAny<Guid>()))
                .Callback<long, Guid>((_, correlationId) => resetCorrelationId = correlationId)
                .ReturnsAsync(true);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            resetCorrelationId.Should().NotBeNull();
            resetCorrelationId.Should().NotBe(Guid.Empty);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.CorrelationId == resetCorrelationId.Value &&
                    message.ApprenticeshipId == 123)),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_When_Reset_Fails_Does_Not_Publish()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = 123,
                    PreEmploymentStatus = (byte)EmploymentValidationStatus.NotChecked
                });

            employmentVerificationService
                .Setup(service => service.ResetPreEmployment(123, It.IsAny<Guid>()))
                .ReturnsAsync(false);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            VerifyNoVerificationRequestPublished();
        }

        [TestCase(EmploymentValidationStatus.Pending)]
        [TestCase(EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentValidationStatus.NotEmployed)]
        public async Task RequestPreEmploymentCheckFromEarning_With_Already_Requested_Record_Does_Nothing(
            EmploymentValidationStatus status)
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = 123,
                    PreEmploymentStatus = (byte)status
                });

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            employmentVerificationService.Verify(
                service => service.ResetPreEmployment(It.IsAny<long>(), It.IsAny<Guid>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_When_Service_Throws_Rethrows_The_Exception()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ThrowsAsync(new InvalidOperationException("Service failure"));

            Func<Task> action = () => CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            var exception = await action.Should().ThrowAsync<InvalidOperationException>();
            exception.Which.Message.Should().Be("Service failure");
            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_When_Publish_Throws_Rethrows_The_Exception()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            employmentVerificationRequestService
                .Setup(sender => sender.Publish(It.IsAny<VerifyNotEmployed>()))
                .ThrowsAsync(new InvalidOperationException("Publish failure"));

            Func<Task> action = () => CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            await action.Should().ThrowAsync<InvalidOperationException>();
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_For_Levy_Employer_Does_Nothing()
        {
            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.Levy, EligibleAge, EmploymentInstalment.First);

            VerifyNothingLookedUpResetOrPublishedForInstalment();
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_For_Learning_Start_Before_October_2026_Does_Nothing()
        {
            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, new DateTime(2026, 9, 30), ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            VerifyNothingLookedUpResetOrPublishedForInstalment();
        }

        [TestCase(25)]
        [TestCase(26)]
        public async Task RequestInstalmentEmploymentCheckFromEarning_For_Learner_Aged_25_Or_Over_Does_Nothing(int age)
        {
            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, age, EmploymentInstalment.First);

            VerifyNothingLookedUpResetOrPublishedForInstalment();
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_Without_Age_At_Start_Of_Learning_Does_Nothing()
        {
            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, null, EmploymentInstalment.First);

            VerifyNothingLookedUpResetOrPublishedForInstalment();
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_For_Learner_Aged_24_Requests_The_Check()
        {
            SetupRecord(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);
            SetupResetInstalment(EmploymentInstalment.First, true);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, 24, EmploymentInstalment.First);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyEmployed>(message => message.ApprenticeshipId == TestApprenticeshipId)),
                Times.Once);
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_With_No_Record_Does_Nothing()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(TestApprenticeshipId))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            VerifyNoInstalmentResetOrPublish();
        }

        [TestCase(EmploymentValidationStatus.NotChecked)]
        [TestCase(EmploymentValidationStatus.Pending)]
        public async Task RequestInstalmentEmploymentCheckFromEarning_When_Pre_Employment_Result_Is_Not_Available_Does_Nothing(
            EmploymentValidationStatus preEmploymentStatus)
        {
            SetupRecord(preEmploymentStatus, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            VerifyNoInstalmentResetOrPublish();
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_With_An_Undefined_Instalment_Throws_And_Does_Not_Publish()
        {
            SetupRecord(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);

            Func<Task> act = () => CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, (EmploymentInstalment)99);

            await act.Should().ThrowAsync<ArgumentOutOfRangeException>();

            employmentVerificationRequestService.Verify(sender => sender.Publish(It.IsAny<VerifyEmployed>()), Times.Never);
        }

        [TestCase(EmploymentInstalment.First, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.First, EmploymentValidationStatus.NotEmployed)]
        [TestCase(EmploymentInstalment.Second, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.Second, EmploymentValidationStatus.NotEmployed)]
        public async Task RequestInstalmentEmploymentCheckFromEarning_With_Not_Checked_Instalment_Resets_It_And_Publishes(
            EmploymentInstalment instalment,
            EmploymentValidationStatus preEmploymentStatus)
        {
            Guid? resetCorrelationId = null;

            SetupRecord(preEmploymentStatus, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);

            employmentVerificationService
                .Setup(service => service.ResetInstalment(TestApprenticeshipId, It.IsAny<Guid>(), instalment))
                .Callback<long, Guid, EmploymentInstalment>((_, correlationId, _) => resetCorrelationId = correlationId)
                .ReturnsAsync(true);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, instalment);

            resetCorrelationId.Should().NotBeNull();
            resetCorrelationId.Should().NotBe(Guid.Empty);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyEmployed>(message =>
                    message.CorrelationId == resetCorrelationId.Value &&
                    message.ApprenticeshipId == TestApprenticeshipId &&
                    message.ULN == TestUln &&
                    message.EmployerAccountIdentifier == TestAccountId &&
                    message.DurationInDays == 1 &&
                    message.Reference ==
                        $"Apprenticeship Hiring Payment Instalment Employment Check - ApprenticeshipId:{TestApprenticeshipId}")),
                Times.Once);
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_Publishes_With_Todays_Date_As_Start_Date()
        {
            VerifyEmployed published = null;

            SetupRecord(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);
            SetupResetInstalment(EmploymentInstalment.First, true);

            employmentVerificationRequestService
                .Setup(sender => sender.Publish(It.IsAny<VerifyEmployed>()))
                .Callback<VerifyEmployed>(message => published = message)
                .Returns(Task.CompletedTask);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            published.Should().NotBeNull();
            published.StartDate.Should().BeCloseTo(DateTime.UtcNow.Date, TimeSpan.FromDays(1));
            published.StartDate.TimeOfDay.Should().Be(TimeSpan.Zero);
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_Does_Not_Publish_A_Pre_Employment_Request()
        {
            SetupRecord(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);
            SetupResetInstalment(EmploymentInstalment.First, true);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            VerifyNoVerificationRequestPublished();
            employmentVerificationService.Verify(
                service => service.ResetPreEmployment(It.IsAny<long>(), It.IsAny<Guid>()),
                Times.Never);
        }

        [TestCase(EmploymentValidationStatus.Pending)]
        [TestCase(EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentValidationStatus.NotEmployed)]
        public async Task RequestInstalmentEmploymentCheckFromEarning_With_Already_Requested_Instalment_Does_Nothing(
            EmploymentValidationStatus instalmentStatus)
        {
            SetupRecord(EmploymentValidationStatus.NotEmployed, instalmentStatus, EmploymentValidationStatus.NotChecked);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            VerifyNoInstalmentResetOrPublish();
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_Only_Looks_At_The_Status_Of_The_Requested_Instalment()
        {
            SetupRecord(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.Pending, EmploymentValidationStatus.NotChecked);
            SetupResetInstalment(EmploymentInstalment.Second, true);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.Second);

            employmentVerificationService.Verify(
                service => service.ResetInstalment(TestApprenticeshipId, It.IsAny<Guid>(), EmploymentInstalment.Second),
                Times.Once);

            employmentVerificationService.Verify(
                service => service.ResetInstalment(It.IsAny<long>(), It.IsAny<Guid>(), EmploymentInstalment.First),
                Times.Never);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.IsAny<VerifyEmployed>()),
                Times.Once);
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_When_Reset_Fails_Does_Not_Publish()
        {
            SetupRecord(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);
            SetupResetInstalment(EmploymentInstalment.First, false);

            await CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.IsAny<VerifyEmployed>()),
                Times.Never);
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_When_Service_Throws_Rethrows_The_Exception()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(TestApprenticeshipId))
                .ThrowsAsync(new InvalidOperationException("Service failure"));

            Func<Task> action = () => CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            var exception = await action.Should().ThrowAsync<InvalidOperationException>();
            exception.Which.Message.Should().Be("Service failure");
            VerifyNoInstalmentResetOrPublish();
        }

        [Test]
        public async Task RequestInstalmentEmploymentCheckFromEarning_When_Publish_Throws_Rethrows_The_Exception()
        {
            SetupRecord(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.NotChecked);
            SetupResetInstalment(EmploymentInstalment.First, true);

            employmentVerificationRequestService
                .Setup(sender => sender.Publish(It.IsAny<VerifyEmployed>()))
                .ThrowsAsync(new InvalidOperationException("Publish failure"));

            Func<Task> action = () => CreateSut().RequestInstalmentEmploymentCheckFromEarning(TestApprenticeshipId, TestUln, TestAccountId, EligibleLearningStartDate, ApprenticeshipEmployerType.NonLevy, EligibleAge, EmploymentInstalment.First);

            await action.Should().ThrowAsync<InvalidOperationException>();
        }

        [TestCase(EmploymentInstalment.First, true, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.First, false, EmploymentValidationStatus.NotEmployed)]
        [TestCase(EmploymentInstalment.Second, true, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.Second, false, EmploymentValidationStatus.NotEmployed)]
        public async Task ProcessInstalmentCompleted_Updates_The_Matching_Instalment_Status(
            EmploymentInstalment instalment,
            bool employed,
            EmploymentValidationStatus expectedStatus)
        {
            var correlationId = Guid.NewGuid();
            var record = new ApprenticeshipEmploymentVerificationModel { ApprenticeshipId = 123 };

            if (instalment == EmploymentInstalment.First)
            {
                record.FirstHiringGrantCorrelationId = correlationId;
                record.SecondHiringGrantCorrelationId = Guid.NewGuid();
            }
            else
            {
                record.FirstHiringGrantCorrelationId = Guid.NewGuid();
                record.SecondHiringGrantCorrelationId = correlationId;
            }

            employmentVerificationService
                .Setup(service => service.GetByInstalmentCorrelationId(correlationId))
                .ReturnsAsync(record);

            employmentVerificationService
                .Setup(service => service.SetInstalmentStatus(correlationId, TestApprenticeshipId, instalment, expectedStatus))
                .ReturnsAsync(true);

            await CreateSut().ProcessInstalmentCompleted(new VerifyEmploymentCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = TestApprenticeshipId,
                Employed = employed
            });

            employmentVerificationService.Verify(
                service => service.SetInstalmentStatus(correlationId, TestApprenticeshipId, instalment, expectedStatus),
                Times.Once);

            employmentVerificationService.Verify(
                service => service.SetInstalmentStatus(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<EmploymentInstalment>(), It.IsAny<EmploymentValidationStatus>()),
                Times.Once);
        }

        [Test]
        public async Task ProcessInstalmentCompleted_Uses_The_Stored_Apprenticeship_Id_When_The_Message_Has_None()
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.GetByInstalmentCorrelationId(correlationId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = TestApprenticeshipId,
                    FirstHiringGrantCorrelationId = correlationId
                });

            employmentVerificationService
                .Setup(service => service.SetInstalmentStatus(correlationId, TestApprenticeshipId, EmploymentInstalment.First, EmploymentValidationStatus.Employed))
                .ReturnsAsync(true);

            await CreateSut().ProcessInstalmentCompleted(new VerifyEmploymentCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = null,
                Employed = true
            });

            employmentVerificationService.Verify(
                service => service.SetInstalmentStatus(correlationId, TestApprenticeshipId, EmploymentInstalment.First, EmploymentValidationStatus.Employed),
                Times.Once);
        }

        [Test]
        public async Task ProcessInstalmentCompleted_Does_Not_Touch_The_Pre_Employment_Status()
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.GetByInstalmentCorrelationId(correlationId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = TestApprenticeshipId,
                    FirstHiringGrantCorrelationId = correlationId
                });

            employmentVerificationService
                .Setup(service => service.SetInstalmentStatus(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<EmploymentInstalment>(), It.IsAny<EmploymentValidationStatus>()))
                .ReturnsAsync(true);

            await CreateSut().ProcessInstalmentCompleted(new VerifyEmploymentCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = TestApprenticeshipId,
                Employed = true
            });

            employmentVerificationService.Verify(
                service => service.SetPreEmploymentStatus(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<EmploymentValidationStatus>()),
                Times.Never);
        }

        [Test]
        public async Task ProcessInstalmentCompleted_When_Record_Is_Not_Found_Completes_Without_Updating()
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.GetByInstalmentCorrelationId(correlationId))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            Func<Task> action = () => CreateSut().ProcessInstalmentCompleted(new VerifyEmploymentCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = TestApprenticeshipId,
                Employed = true
            });

            await action.Should().NotThrowAsync();

            employmentVerificationService.Verify(
                service => service.SetInstalmentStatus(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<EmploymentInstalment>(), It.IsAny<EmploymentValidationStatus>()),
                Times.Never);
        }

        [Test]
        public async Task ProcessInstalmentCompleted_When_Update_Returns_False_Completes_Without_Retrying()
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.GetByInstalmentCorrelationId(correlationId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = TestApprenticeshipId,
                    SecondHiringGrantCorrelationId = correlationId
                });

            employmentVerificationService
                .Setup(service => service.SetInstalmentStatus(correlationId, TestApprenticeshipId, EmploymentInstalment.Second, EmploymentValidationStatus.NotEmployed))
                .ReturnsAsync(false);

            Func<Task> action = () => CreateSut().ProcessInstalmentCompleted(new VerifyEmploymentCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = TestApprenticeshipId,
                Employed = false
            });

            await action.Should().NotThrowAsync();

            employmentVerificationService.Verify(
                service => service.SetInstalmentStatus(correlationId, TestApprenticeshipId, EmploymentInstalment.Second, EmploymentValidationStatus.NotEmployed),
                Times.Once);
        }

        [Test]
        public async Task ProcessInstalmentCompleted_With_Null_Message_Throws_ArgumentNullException()
        {
            Func<Task> action = () => CreateSut().ProcessInstalmentCompleted(null);

            await action.Should().ThrowAsync<ArgumentNullException>();
        }

        [Test]
        public async Task ProcessInstalmentCompleted_When_Service_Throws_Rethrows_The_Exception()
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.GetByInstalmentCorrelationId(correlationId))
                .ThrowsAsync(new InvalidOperationException("Service failure"));

            Func<Task> action = () => CreateSut().ProcessInstalmentCompleted(new VerifyEmploymentCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = TestApprenticeshipId,
                Employed = true
            });

            var exception = await action.Should().ThrowAsync<InvalidOperationException>();
            exception.Which.Message.Should().Be("Service failure");
        }

        private void SetupRecord(
            EmploymentValidationStatus preEmploymentStatus,
            EmploymentValidationStatus firstStatus,
            EmploymentValidationStatus secondStatus)
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(TestApprenticeshipId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = TestApprenticeshipId,
                    PreEmploymentStatus = (byte)preEmploymentStatus,
                    FirstHiringGrantStatus = (byte)firstStatus,
                    SecondHiringGrantStatus = (byte)secondStatus
                });
        }

        private void SetupResetInstalment(EmploymentInstalment instalment, bool result)
        {
            employmentVerificationService
                .Setup(service => service.ResetInstalment(TestApprenticeshipId, It.IsAny<Guid>(), instalment))
                .ReturnsAsync(result);
        }

        private void VerifyNothingLookedUpResetOrPublishedForInstalment()
        {
            employmentVerificationService.Verify(
                service => service.GetByApprenticeshipId(It.IsAny<long>()),
                Times.Never);

            VerifyNoInstalmentResetOrPublish();
        }

        private void VerifyNoInstalmentResetOrPublish()
        {
            employmentVerificationService.Verify(
                service => service.ResetInstalment(It.IsAny<long>(), It.IsAny<Guid>(), It.IsAny<EmploymentInstalment>()),
                Times.Never);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.IsAny<VerifyEmployed>()),
                Times.Never);
        }

        private ApprenticeshipHiringPaymentProcessor CreateSut()
        {
            return new ApprenticeshipHiringPaymentProcessor(
                logger.Object,
                employmentVerificationRequestService.Object,
                employmentVerificationService.Object);
        }

        private void SetupMappedModel(bool isLevyPayer)
        {
            mapper
                .Setup(instance => instance.Map<ApprenticeshipModel>(It.IsAny<object>()))
                .Returns(new ApprenticeshipModel
                {
                    IsLevyPayer = isLevyPayer,
                    Uln = 456789
                });
        }

        private static ApprenticeshipCreatedEvent CreateEvent(DateTime startDate, DateTime dateOfBirth)
        {
            return new ApprenticeshipCreatedEvent
            {
                AccountId = 987,
                ApprenticeshipId = 123,
                Uln = "456789",
                StartDate = startDate,
                DateOfBirth = dateOfBirth
            };
        }

        private void VerifyNothingLookedUpSavedOrPublished()
        {
            employmentVerificationService.Verify(
                service => service.GetByApprenticeshipId(It.IsAny<long>()),
                Times.Never);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            employmentVerificationService.Verify(
                service => service.ResetPreEmployment(It.IsAny<long>(), It.IsAny<Guid>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        private void VerifyNoVerificationRequestPublished()
        {
            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.IsAny<VerifyNotEmployed>()),
                Times.Never);
        }
    }
}