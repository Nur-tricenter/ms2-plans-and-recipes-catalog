using Catalog.Application.UseCase.DomainEventHandler;
using Catalog.Domain.Event.Recipe;
using Joseco.DDD.Core.Abstractions;
using Joseco.Outbox.Contracts.Model;
using Joseco.Outbox.Contracts.Service;
using Moq;
using Xunit;

namespace Catalog.Tests.Application
{
    public class SaveInOutboxWhenIngredientRemovedFromRecipeTests
    {
        private readonly Mock<IOutboxService<DomainEvent>> _outboxServiceMock;
        private readonly SaveInOutboxWhenIngredientRemovedFromRecipe _handler;

        public SaveInOutboxWhenIngredientRemovedFromRecipeTests()
        {
            _outboxServiceMock = new Mock<IOutboxService<DomainEvent>>();
            _handler = new SaveInOutboxWhenIngredientRemovedFromRecipe(_outboxServiceMock.Object);
        }

        [Fact]
        public async Task Handle_IngredientRemovedFromRecipe_StagesOutboxMessageWithTheEventAsContent()
        {
            // Arrange
            var notification = new IngredientRemovedFromRecipe(Guid.NewGuid(), Guid.NewGuid(), 1m);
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
