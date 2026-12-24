using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Auth;
using BrainArena.Application.Matches;
using BrainArena.Application.Questions;
using BrainArena.Application.Rooms;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

/// <summary>
/// Transcription end to end: an admin uploads recorded questions, a guest plays a solo match, the audio is
/// only downloadable while its question is open, and the transcript is revealed only afterwards. Also
/// covers the admin question list, which used to fail once generated questions were persisted.
/// </summary>
public class TranscriptionFlowTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    private const int QuestionCount = 5;
    private static readonly byte[] Recording = [0x49, 0x44, 0x33, 0x03, 0x00, 0x00, 0x00, 0x00, 0x21, 0x76];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task AdminUploadsRecordings_GuestTranscribes_AudioIsGatedToTheOpenQuestion()
    {
        var anonymous = factory.CreateClient();
        var admin = await CreateAdminAsync();
        var adminClient = ClientFor(admin.Token);

        var transcripts = Enumerable.Range(1, QuestionCount).Select(i => $"Frase número {i}, ¿la oyes?").ToList();
        foreach (var transcript in transcripts)
        {
            var upload = await UploadAsync(adminClient, transcript);
            Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        }

        // Regression: generated question rows in the bank used to make this list throw a 500.
        await InsertGeneratedCalculationQuestionAsync();
        var list = await adminClient.GetAsync("/api/questions");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var listed = await list.Content.ReadFromJsonAsync<List<QuestionDto>>(JsonOptions);
        Assert.DoesNotContain(listed!, q => transcripts.Contains(q.Text));

        var createResponse = await anonymous.PostAsJsonAsync("/api/rooms", new
        {
            name = "Transcripcion Practica",
            topic = "Geography",
            maxPlayers = 1,
            minPlayersToStart = 1,
            questionCount = QuestionCount,
            secondsPerQuestion = 10,
            isPrivate = false,
            gameMode = TranscriptionGameMode.Key,
            kind = "Solitary",
            difficulty = "Easy"
        }, JsonOptions);
        createResponse.EnsureSuccessStatusCode();
        var created = (await createResponse.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!;
        var roomId = created.Room.Id;

        var started = new ConcurrentQueue<QuestionClientPayload>();
        var matchEnded = new TaskCompletionSource<MatchEndedPayload>();
        await using var conn = BuildHubConnection(created.GuestAuth!.Token);
        conn.On<QuestionClientPayload>("QuestionStarted", q => started.Enqueue(q));
        conn.On<MatchEndedPayload>("MatchEnded", m => matchEnded.TrySetResult(m));
        await conn.StartAsync();
        await conn.InvokeAsync("JoinRoomGroup", roomId);

        var firstAudioChecked = false;
        Guid? firstMatchQuestionId = null;
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (!matchEnded.Task.IsCompleted && DateTime.UtcNow < deadline)
        {
            while (started.TryDequeue(out var question))
            {
                firstMatchQuestionId ??= question.MatchQuestionId;
                Assert.DoesNotContain("Frase número", question.Text);

                // While the question is open the recording is playable and matches what was uploaded.
                var audio = await anonymous.GetAsync($"/api/matches/questions/{question.MatchQuestionId}/audio");
                Assert.Equal(HttpStatusCode.OK, audio.StatusCode);
                Assert.Equal("audio/mpeg", audio.Content.Headers.ContentType?.MediaType);
                Assert.Equal(Recording, await audio.Content.ReadAsByteArrayAsync());
                firstAudioChecked = true;

                var transcript = await TranscriptAsync(question.MatchQuestionId);
                await conn.InvokeAsync("SubmitAnswer", roomId, question.MatchQuestionId, null, null, transcript);
            }

            await Task.Delay(50);
        }

        Assert.True(matchEnded.Task.IsCompletedSuccessfully, "The transcription match did not finish within the expected time.");
        var ended = await matchEnded.Task;
        Assert.True(firstAudioChecked);
        Assert.True(Assert.Single(ended.Ranking).Score > 0);
        Assert.All(ended.Review, entry => Assert.False(string.IsNullOrWhiteSpace(entry.CorrectTextAnswer)));

        // Once the match is over nothing is open any more, so the recording can't be fetched.
        var afterClose = await anonymous.GetAsync($"/api/matches/questions/{firstMatchQuestionId}/audio");
        Assert.Equal(HttpStatusCode.NotFound, afterClose.StatusCode);
    }

    [Fact]
    public async Task PrivateRecordingRequiresMembershipEvenDuringAnOpenQuestion()
    {
        var host = ClientFor((await CreateAdminAsync()).Token);
        for (var i = 0; i < QuestionCount; i++)
            (await UploadAsync(host, $"Grabación privada número {i}")).EnsureSuccessStatusCode();

        var created = await host.PostAsJsonAsync("/api/rooms", new
        {
            name = "Private audio", topic = "Geography", maxPlayers = 2, minPlayersToStart = 2,
            questionCount = QuestionCount, secondsPerQuestion = 10, isPrivate = true,
            gameMode = TranscriptionGameMode.Key
        });
        created.EnsureSuccessStatusCode();
        var room = (await created.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room;
        var player = await RegisterAsync("listener");
        using var member = ClientFor(player.Token);
        using var outsider = ClientFor((await RegisterAsync("other")).Token);
        await using var connection = BuildHubConnection(player.Token);
        var questions = System.Threading.Channels.Channel.CreateUnbounded<QuestionClientPayload>();
        connection.On<QuestionClientPayload>("QuestionStarted", q => { questions.Writer.TryWrite(q); });
        var ended = new TaskCompletionSource<MatchEndedPayload>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<MatchEndedPayload>("MatchEnded", payload => ended.TrySetResult(payload));
        await connection.StartAsync();
        (await member.PostAsJsonAsync("/api/rooms/join-by-code", new { code = room.ShareCode })).EnsureSuccessStatusCode();
        await connection.InvokeAsync("JoinRoomGroup", room.Id);
        for (var i = 0; i < QuestionCount; i++)
        {
            var q = await questions.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(8));
            var path = $"/api/matches/questions/{q.MatchQuestionId}/audio";
            Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(path)).StatusCode);
            Assert.Equal(Recording, await member.GetByteArrayAsync(path));
            await connection.InvokeAsync("SubmitAnswer", room.Id, q.MatchQuestionId, null, null, await TranscriptAsync(q.MatchQuestionId));
        }
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task UnknownQuestion_HasNoAudio()
    {
        var response = await factory.CreateClient().GetAsync($"/api/matches/questions/{Guid.NewGuid()}/audio");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task NonAdmins_CannotUploadRecordings()
    {
        var player = await RegisterAsync("transcriptionplayer");

        var response = await UploadAsync(ClientFor(player.Token), "Hola a todos desde el jugador");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static MultipartFormDataContent FormFor(string transcript)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("Geography"), "topic" },
            { new StringContent("es"), "language" },
            { new StringContent(transcript), "transcript" }
        };
        var audio = new ByteArrayContent(Recording);
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/mpeg");
        form.Add(audio, "audio", "grabacion.mp3");
        return form;
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, string transcript) =>
        client.PostAsync("/api/questions/transcription", FormFor(transcript));

    private async Task<string> TranscriptAsync(Guid matchQuestionId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        var matchQuestion = await db.MatchQuestions.Include(mq => mq.Question)
            .SingleAsync(mq => mq.Id == matchQuestionId);
        return matchQuestion.Question!.CorrectTextAnswer!;
    }

    private async Task InsertGeneratedCalculationQuestionAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        db.Questions.Add(new Question
        {
            Id = Guid.NewGuid(),
            Topic = RoomTopic.Math,
            Type = QuestionType.Calculation,
            Text = "2 + 2 = ?",
            CorrectNumericAnswer = 4,
            Explanation = "2 + 2 = 4"
        });
        await db.SaveChangesAsync();
    }

    private async Task<AuthResponse> CreateAdminAsync()
    {
        var registered = await RegisterAsync("transcriptionadmin");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == registered.UserId);
            user.Role = UserRole.Admin;
            await db.SaveChangesAsync();
        }

        // The role lives in the token, so log in again to get an admin token.
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(EmailFor(registered), "P@ssw0rd123"));
        login.EnsureSuccessStatusCode();
        return (await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private readonly ConcurrentDictionary<Guid, string> _emails = new();

    private string EmailFor(AuthResponse registered) => _emails[registered.UserId];

    private async Task<AuthResponse> RegisterAsync(string namePrefix)
    {
        var email = $"{namePrefix}-{Guid.NewGuid():N}@example.com";
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            Email: email,
            Password: "P@ssw0rd123",
            DisplayName: namePrefix));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
        _emails[auth.UserId] = email;
        return auth;
    }

    private HttpClient ClientFor(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private HubConnection BuildHubConnection(string token)
    {
        var uri = new Uri(factory.Server.BaseAddress, "hubs/room");
        return new HubConnectionBuilder()
            .WithUrl(uri, options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }
}
