using BrainArena.Application.Abstractions;
using BrainArena.Application.Auth;
using BrainArena.Application.Chat;
using BrainArena.Application.Matches;
using BrainArena.Application.Questions;
using BrainArena.Application.Ratings;
using BrainArena.Application.Rooms;
using BrainArena.Application.Store;
using BrainArena.Application.Tournaments;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IRoomService, RoomService>();
        services.AddScoped<IQuestionService, QuestionService>();
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<ITournamentService, TournamentService>();
        services.AddScoped<IStoreService, StoreService>();
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<IGameMode, MultipleChoiceGameMode>();
        services.AddSingleton<IGameMode, CalculationGameMode>();
        services.AddSingleton<IGameMode, FlashArithmeticGameMode>();
        services.AddSingleton<IGameMode, SimonMemoryGameMode>();
        services.AddSingleton<IGameMode, EquationGameMode>();
        services.AddSingleton<IGameMode, TranscriptionGameMode>();
        services.AddSingleton<IGameModeRegistry, GameModeRegistry>();
        services.AddSingleton<IChatRateLimiter, ChatRateLimiter>();
        services.AddSingleton<PhoneVerificationStore>();
        services.AddScoped<IRatingService, RatingService>();
        services.AddScoped<IMatchmakingService, MatchmakingService>();
        services.AddSingleton<TournamentAdvancementLock>();

        return services;
    }
}
