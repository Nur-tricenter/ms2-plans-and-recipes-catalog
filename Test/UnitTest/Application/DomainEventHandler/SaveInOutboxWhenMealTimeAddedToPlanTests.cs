using Catalog.Application.UseCase.DomainEventHandler;
using Catalog.Domain.Event.MealPlan;
using Joseco.DDD.Core.Abstractions;
using Joseco.Outbox.Contracts.Model;
using Joseco.Outbox.Contracts.Service;
using Moq;
using Xunit;

namespace Catalog.Tests.Application
{
    public class SaveInOutboxWhenMealTimeAddedToPlanTests
    {
        private readonly Mock<IOutboxService<DomainEvent>> _outboxServiceMock;
        private readonly SaveInOutboxWhenMealTimeAddedToPlan _handler;

        public SaveInOutboxWhenMealTimeAddedToPlanTests()
        {
            _outboxServiceMock = new Mock<IOutboxService<DomainEvent>>();
            _handler = new SaveInOutboxWhenMealTimeAddedToPlan(_outboxServiceMock.Object);
        }

        [Fact]
        public async Task Handle_MealTimeAddedToPlan_StagesOutboxMessageWithTheEventAsContent()
        {
            // Arrange
            var notification = new MealTimeAddedToPlan(Guid.NewGuid(), 1, Guid.NewGuid(), "DESAYUNO", 1);
            OutboxMessage<DomainEvent>? staged = null;

            _outboxServiceMock
                .Setup(x => x.AddAsync(It.IsAny<OutboxMessage<DomainEvent>>()))
                .Callback<OutboxMessage<DomainEvent>>(message => staged = message)
                .Returns(Task.CompletedTask);

            // Act
            await _handler.Handle(notification, CancellationToken.None);

            // Assert
            Assert.NotNull(staged);
            Assert.False(staged!.Processed);
            Assert.Same(notification, staged.Content);
            _outboxServiceMock.Verify(
                x => x.AddAsync(It.IsAny<OutboxMessage<DomainEvent>>()),
                Times.Once);
        }
    }
}
