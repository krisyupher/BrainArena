using BrainArena.Application.Abstractions;
using BrainArena.Application.Store;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Fakes;

public class FakeUserRepository : IUserRepository
{
    private readonly Dictionary<Guid, User> _users = new();

    public User Seed(string displayName = "Player")
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = $"{Guid.NewGuid()}@example.com",
            DisplayName = displayName,
            PasswordHash = "irrelevant",
            Role = UserRole.Player,
            CreatedAt = DateTimeOffset.UtcNow
        };
        _users[user.Id] = user;
        return user;
    }

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) =>
        Task.FromResult(_users.Values.FirstOrDefault(u => u.Email == email));

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_users.GetValueOrDefault(id));

    public Task<User?> GetByGoogleSubjectAsync(string subject, CancellationToken ct = default) =>
        Task.FromResult(_users.Values.FirstOrDefault(u => u.GoogleSubject == subject));

    public Task<User?> GetByFacebookIdAsync(string facebookId, CancellationToken ct = default) =>
        Task.FromResult(_users.Values.FirstOrDefault(u => u.FacebookId == facebookId));

    public Task<User?> GetByPhoneNumberAsync(string phoneNumber, CancellationToken ct = default) =>
        Task.FromResult(_users.Values.FirstOrDefault(u => u.PhoneNumber == phoneNumber));

    public IReadOnlyCollection<User> All => _users.Values;

    public Task AddAsync(User user, CancellationToken ct = default)
    {
        _users[user.Id] = user;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public class FakeRoomRepository : IRoomRepository
{
    private readonly Dictionary<Guid, Room> _rooms = new();

    public Task<List<Room>> GetOpenRoomsAsync(CancellationToken ct = default) =>
        Task.FromResult(_rooms.Values
            .Where(r => !r.IsPrivate && (r.Status == RoomStatus.Waiting || r.Status == RoomStatus.InProgress))
            .ToList());

    public Task<Room?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_rooms.GetValueOrDefault(id));

    public Task<Room?> GetByShareCodeAsync(string shareCode, CancellationToken ct = default) =>
        Task.FromResult(_rooms.Values.FirstOrDefault(r => r.ShareCode == shareCode));

    public Task AddAsync(Room room, CancellationToken ct = default)
    {
        _rooms[room.Id] = room;
        return Task.CompletedTask;
    }

    public Task<RoomStatus?> GetStatusNoTrackingAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_rooms.TryGetValue(id, out var room) ? room.Status : (RoomStatus?)null);

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public class FakeRoomNotifier : IRoomNotifier
{
    public int NotificationCount { get; private set; }
    public int RoomUpdatedCount { get; private set; }

    public Task NotifyRoomListChangedAsync(CancellationToken ct = default)
    {
        NotificationCount++;
        return Task.CompletedTask;
    }

    public Task NotifyRoomUpdatedAsync(Guid roomId, CancellationToken ct = default)
    {
        RoomUpdatedCount++;
        return Task.CompletedTask;
    }
}

public class FakeQuestionRepository : IQuestionRepository
{
    private readonly Dictionary<Guid, Question> _questions = new();
    private readonly Dictionary<Guid, QuestionAudio> _audio = new();

    public Task<List<Question>> GetRandomByTopicAsync(RoomTopic topic, int count, CancellationToken ct = default) =>
        Task.FromResult(_questions.Values.Where(q => topic == RoomTopic.All || q.Topic == topic).Take(count).ToList());

    public Task<List<QuestionLevel>> GetLevelsByTopicAsync(RoomTopic topic, CancellationToken ct = default) =>
        Task.FromResult(_questions.Values.Where(q => topic == RoomTopic.All || q.Topic == topic)
            .Select(q => new QuestionLevel(q.Id, q.Difficulty)).ToList());

    public Task<List<Question>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult(_questions.Values.Where(q => ids.Contains(q.Id)).ToList());

    public Task<int> CountAsync(CancellationToken ct = default) => Task.FromResult(_questions.Count);

    public Task<List<Question>> GetRandomByTypeAndTopicAsync(QuestionType type, RoomTopic topic, int count, CancellationToken ct = default) =>
        Task.FromResult(_questions.Values.Where(q => q.Type == type && q.Topic == topic).Take(count).ToList());

    public Task AddAudioAsync(QuestionAudio audio, CancellationToken ct = default)
    {
        _audio[audio.QuestionId] = audio;
        return Task.CompletedTask;
    }

    public Task<QuestionAudio?> GetAudioAsync(Guid questionId, CancellationToken ct = default) =>
        Task.FromResult(_audio.GetValueOrDefault(questionId));

    public Task<List<Question>> GetAllAsync(RoomTopic? topic, CancellationToken ct = default) =>
        Task.FromResult(_questions.Values.Where(q => topic == null || q.Topic == topic).ToList());

    public Task<Question?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_questions.GetValueOrDefault(id));

    public Task AddAsync(Question question, CancellationToken ct = default)
    {
        _questions[question.Id] = question;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public class FakeChatRepository : IChatRepository
{
    private readonly Dictionary<Guid, ChatMessage> _messages = new();

    public Task<List<ChatMessage>> GetByRoomIdAsync(Guid roomId, CancellationToken ct = default) =>
        Task.FromResult(_messages.Values.Where(m => m.RoomId == roomId).OrderBy(m => m.SentAt).ToList());

    public Task<ChatMessage?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_messages.GetValueOrDefault(id));

    public Task AddAsync(ChatMessage message, CancellationToken ct = default)
    {
        _messages[message.Id] = message;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>Always allows sends — used by tests that aren't specifically exercising the rate limit.</summary>
public class AlwaysAllowRateLimiter : IChatRateLimiter
{
    public bool TryConsume(Guid userId) => true;
}

/// <summary>Deterministic, insecure stand-ins — never used outside tests.</summary>
public class FakePasswordHasher : IPasswordHasher
{
    public string Hash(User user, string password) => $"hashed:{password}";

    public bool Verify(User user, string hash, string password) => hash == $"hashed:{password}";
}

public class FakeJwtTokenService : IJwtTokenService
{
    public string GenerateToken(User user) => $"token-for-{user.Id}";
}

public class FakeMatchOrchestrator : IMatchOrchestrator
{
    public int AutoStartAttempts { get; private set; }
    public Guid? LastAutoStartRoomId { get; private set; }

    public Guid? OpenQuestionId(Guid matchQuestionId, Guid? userId) => null;

    public bool HasActiveMatch(Guid roomId) => false;

    public Task TryAutoStartAsync(Guid roomId, CancellationToken ct = default)
    {
        AutoStartAttempts++;
        LastAutoStartRoomId = roomId;
        return Task.CompletedTask;
    }

    public Task StartNowAsync(Guid roomId, Guid requestingUserId, CancellationToken ct = default) => Task.CompletedTask;

    public Task SubmitAnswerAsync(Guid roomId, Guid userId, Guid matchQuestionId, BrainArena.Application.Matches.SubmittedAnswer answer) => Task.CompletedTask;

    public BrainArena.Application.Matches.MatchResyncPayload? Join(Guid roomId, Guid userId) => null;

    public BrainArena.Application.Matches.MatchSpectatorSyncPayload? Snapshot(Guid roomId) => null;

    public void MarkDisconnected(Guid roomId, Guid userId)
    {
    }
}

public class FakeStoreRepository : IStoreRepository
{
    private readonly Dictionary<string, Product> _products = new()
    {
        ["flash-arithmetic"] = new Product { Key = "flash-arithmetic", Name = "Suma rápida", PriceCop = 9900 },
        ["equations"] = new Product { Key = "equations", Name = "Resolver ecuaciones", PriceCop = 14900 },
        ["theme-neon"] = new Product { Key = "theme-neon", Name = "Neón synthwave", Kind = BrainArena.Domain.Enums.ProductKind.Theme, PriceCop = 11900 }
    };

    private readonly List<Purchase> _purchases = [];

    public Task<List<Product>> GetActiveProductsAsync(CancellationToken ct = default) =>
        Task.FromResult(_products.Values.Where(p => p.IsActive).ToList());

    public Task<Product?> GetProductAsync(string key, CancellationToken ct = default) =>
        Task.FromResult(_products.GetValueOrDefault(key));

    public Task<Purchase?> GetPurchaseAsync(Guid userId, string productKey, CancellationToken ct = default) =>
        Task.FromResult(_purchases.FirstOrDefault(p => p.UserId == userId && p.ProductKey == productKey));

    public Task<HashSet<string>> GetCompletedProductKeysAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult(_purchases
            .Where(p => p.UserId == userId && p.Status == PurchaseStatus.Completed)
            .Select(p => p.ProductKey)
            .ToHashSet());

    public Task<Purchase?> GetPurchaseByIdAsync(Guid purchaseId, CancellationToken ct = default) =>
        Task.FromResult(_purchases.FirstOrDefault(p => p.Id == purchaseId));

    public Task AddPurchaseAsync(Purchase purchase, CancellationToken ct = default)
    {
        _purchases.Add(purchase);
        return Task.CompletedTask;
    }

    private readonly List<(Guid UserId, HostedMatchTime Match)> _hostedMatches = [];

    public void AddHostedMatch(Guid userId, HostedMatchTime match) => _hostedMatches.Add((userId, match));

    public Task<List<HostedMatchTime>> GetHostedMatchTimesAsync(Guid userId, DateTimeOffset since, CancellationToken ct = default) =>
        Task.FromResult(_hostedMatches.Where(h => h.UserId == userId && h.Match.StartedAt >= since).Select(h => h.Match).ToList());

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;

    public int PurchaseCount => _purchases.Count;
}

public class FakePaymentGateway : IPaymentGateway
{
    public string Mode { get; set; } = "Simulated";
    public bool CompletesImmediately { get; set; } = true;
    public PaymentStatusDto? Payment { get; set; }
    public bool Authentic { get; set; } = true;
    public int CheckoutCount { get; private set; }

    public Task<string?> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct = default)
    {
        CheckoutCount++;
        return Task.FromResult<string?>(CompletesImmediately ? null : "https://pay.example/checkout/1");
    }

    public Task<PaymentStatusDto?> GetPaymentAsync(string paymentId, CancellationToken ct = default) =>
        Task.FromResult(Payment);

    public bool IsWebhookAuthentic(string? signatureHeader, string? requestId, string dataId) => Authentic;
}
