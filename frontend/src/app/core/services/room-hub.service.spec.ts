import { TestBed } from '@angular/core/testing';
import { HubConnection, HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
import { AuthService } from './auth.service';
import { RoomHubService } from './room-hub.service';

describe('RoomHubService room isolation', () => {
  afterEach(() => vi.restoreAllMocks());

  it('drops delayed frames from a previous room and stops forwarding after leave', async () => {
    const handlers = new Map<string, (event: { roomId: string }) => void>();
    const connection = {
      state: HubConnectionState.Connected,
      on: (name: string, handler: (event: { roomId: string }) => void) => handlers.set(name, handler),
      onreconnecting: vi.fn(), onreconnected: vi.fn(), onclose: vi.fn(),
      start: vi.fn().mockResolvedValue(undefined), invoke: vi.fn().mockResolvedValue(undefined)
    };
    vi.spyOn(HubConnectionBuilder.prototype, 'build').mockReturnValue(connection as unknown as HubConnection);
    TestBed.configureTestingModule({ providers: [{ provide: AuthService, useValue: { token: () => null } }] });
    const hub = TestBed.inject(RoomHubService);
    const received = vi.fn();
    hub.questionStarted.subscribe(received);
    hub.questionRevealed.subscribe(received);
    hub.matchResync.subscribe(received);
    hub.matchSpectatorSync.subscribe(received);
    hub.matchEnded.subscribe(received);
    await hub.joinRoomGroup('old');
    await hub.joinAsSpectator('new');
    for (const name of ['QuestionStarted', 'QuestionRevealed', 'MatchResync', 'MatchSpectatorSync', 'MatchEnded']) {
      handlers.get(name)!({ roomId: 'old' });
    }
    handlers.get('QuestionStarted')!({ roomId: 'new' });
    await hub.leaveAsSpectator('new');
    handlers.get('MatchEnded')!({ roomId: 'new' });
    expect(received).toHaveBeenCalledExactlyOnceWith({ roomId: 'new' });
  });
});
