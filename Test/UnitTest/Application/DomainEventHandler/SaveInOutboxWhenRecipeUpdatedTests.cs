using Catalog.Application.UseCase.DomainEventHandler;
using Catalog.Domain.Event.Recipe;
using Joseco.DDD.Core.Abstractions;
using Joseco.Outbox.Contracts.Model;
using Joseco.Outbox.Contracts.Service;
using Moq;
using Xunit;

namespace Catalog.Tests.Application
{
    public class SaveInOutboxWhenRecipeUpdatedTests
    {
        private readonly Mock<IOutboxService<DomainEvent>> _outboxServiceMock;
        private readonly SaveInOutboxWhenRecipeUpdated _handler;

        public SaveInOutboxWhenRecipeUpdatedTests()
        {
            _outboxServiceMock = new Mock<IOutboxService<DomainEvent>>();
            _handler = new SaveInOutboxWhenRecipeUpdated(_outboxServiceMock.Object);
        }

        [Fact]
        public async Task Handle_RecipeUpdated_StagesOutboxMessageWithTheEventAsContent()
        {
            // Arrange
            var notification = new RecipeUpdated(Guid.NewGuid(), "Ensalada de frutas", "Picar y mezclar.");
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
