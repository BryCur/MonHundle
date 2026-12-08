import { beforeEach, describe, expect, it } from 'vitest';
import { HttpResponse, http } from 'msw';
import { createPinia, setActivePinia } from 'pinia';
import { server } from '@test-utils/vitest/setup';
import {
    BEARER_TOKEN_USER_ID,
    EXISTING_GAME_ID,
    MOCK_UNLIMITED_START_GAME_ID,
    MONSTER_CODE_NARGACUGA,
    MONSTER_CODE_RATHALOS,
    SHAPE_TEST_GAME_ID,
    buildGameStateResponse,
    buildGuessResponse,
} from '@test-utils/vitest/fixtures';
import { UnlimitedGameApi } from '@/services/ApiService/UnlimitedGameApi';
import { UnlimitedGameService } from '@/services/UnlimitedGameService';
import { useGameStore } from '@/stores/GameStore';
import GameStatus from '@/domain/GameStatus';
import { GameModes, GameStates, type MakeGuessBody } from '@/domain/ApiModels';
import { CookieKeys, deleteCookie, getCookie } from '@/services/CookieService';
import { clearStoredUserId, setStoredUserId } from '@/services/LocalStorageService';
import { GameNotSetError } from '@/domain/errors/GameNotSetError';
import { UnexpectedApiError } from '@/domain/errors/UnexpectedApiError';

// Test the whole code chaine from the service layer with only network calls (fetch) faked.
describe('UnlimitedGameService — starting a game (integration)', () => {
    beforeEach(() => {
        setActivePinia(createPinia());
        clearStoredUserId();
        deleteCookie(CookieKeys.CURRENT_UNLIMITED_GAME);
    });

    it('starts a new game end-to-end: real fetch call, store updated, cookie persisted', async () => {
        server.use(
            http.post('*/game/unlimited/start', () =>
                HttpResponse.json(MOCK_UNLIMITED_START_GAME_ID),
            ),
        );

        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());

        const gameId = await gameService.startNewGame();

        expect(gameId).toBe(MOCK_UNLIMITED_START_GAME_ID);

        const gameStore = useGameStore();
        expect(gameStore.game).toMatchObject({
            gameId: MOCK_UNLIMITED_START_GAME_ID,
            gameMode: GameModes.Unlimited,
        });

        expect(getCookie(CookieKeys.CURRENT_UNLIMITED_GAME)).toBe(MOCK_UNLIMITED_START_GAME_ID);
    });

    it('sends a well-formed request to start a game: POST, no body', async () => {
        let capturedMethod: string | null = null;
        let capturedBody: string | null = null;
        server.use(
            http.post('*/game/unlimited/start', async ({ request }) => {
                capturedMethod = request.method;
                capturedBody = await request.text();
                return HttpResponse.json(MOCK_UNLIMITED_START_GAME_ID);
            }),
        );

        await new UnlimitedGameService(new UnlimitedGameApi(), useGameStore()).startNewGame();

        expect(capturedMethod).toBe('POST');
        expect(capturedBody).toBe('');
    });

    it('sends the stored user id as a Bearer token on the real request', async () => {
        setStoredUserId(BEARER_TOKEN_USER_ID);

        let receivedAuthHeader: string | null = null;
        server.use(
            http.post('*/game/unlimited/start', ({ request }) => {
                receivedAuthHeader = request.headers.get('Authorization');
                return HttpResponse.json(MOCK_UNLIMITED_START_GAME_ID);
            }),
        );

        await new UnlimitedGameService(new UnlimitedGameApi(), useGameStore()).startNewGame();

        expect(receivedAuthHeader).toBe(`Bearer ${BEARER_TOKEN_USER_ID}`);
    });

    it('propagates a backend error instead of silently creating a game', async () => {
        server.use(
            http.post('*/game/unlimited/start', () => new HttpResponse(null, { status: 500 })),
        );

        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());
        const request = gameService.startNewGame();

        await expect(request).rejects.toBeInstanceOf(UnexpectedApiError);
        await expect(request).rejects.toMatchObject({ httpStatus: 500 });
        expect(useGameStore().game).toBeNull();
    });
});

describe('UnlimitedGameService — making a guess (integration)', () => {
    beforeEach(() => {
        setActivePinia(createPinia());
        // makeGuess() only ever mutates an existing game (addGuess/setState) — it never creates one
        useGameStore().setGame(new GameStatus(EXISTING_GAME_ID, GameModes.Unlimited));
    });

    it('sends a well-formed guess request body, with the game id taken from the store', async () => {
        useGameStore().setGame(new GameStatus(SHAPE_TEST_GAME_ID, GameModes.Unlimited));
        let capturedBody: MakeGuessBody | null = null;
        server.use(
            http.post('*/game/unlimited/guess', async ({ request }) => {
                capturedBody = (await request.json()) as MakeGuessBody;
                return HttpResponse.json(
                    buildGuessResponse({ monsterCode: MONSTER_CODE_NARGACUGA }),
                );
            }),
        );

        await new UnlimitedGameService(new UnlimitedGameApi(), useGameStore()).makeGuess(
            MONSTER_CODE_NARGACUGA,
        );

        expect(capturedBody).toEqual({
            gameId: SHAPE_TEST_GAME_ID,
            guessId: MONSTER_CODE_NARGACUGA,
        } satisfies MakeGuessBody);
    });

    it('sends the guess and records the result in the store', async () => {
        server.use(
            http.post('*/game/unlimited/guess', () => {
                return HttpResponse.json(
                    buildGuessResponse({ gameStateAfterGuess: GameStates.Ongoing }),
                );
            }),
        );

        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());

        await gameService.makeGuess(MONSTER_CODE_RATHALOS);

        const gameStore = useGameStore();
        expect(gameStore.game?.guesses).toHaveLength(1);
        expect(gameStore.game?.guesses[0]).toMatchObject({ monsterCode: MONSTER_CODE_RATHALOS });
        expect(gameStore.game?.state).toBe(GameStates.Ongoing);
    });

    it('propagates a Win state from the response to the store', async () => {
        server.use(
            http.post('*/game/unlimited/guess', () => {
                return HttpResponse.json(
                    buildGuessResponse({ gameStateAfterGuess: GameStates.Win }),
                );
            }),
        );

        await new UnlimitedGameService(new UnlimitedGameApi(), useGameStore()).makeGuess(
            MONSTER_CODE_RATHALOS,
        );

        expect(useGameStore().game?.state).toBe(GameStates.Win);
    });

    it('propagates a backend error instead of silently recording a guess', async () => {
        server.use(
            http.post('*/game/unlimited/guess', () => new HttpResponse(null, { status: 400 })),
        );

        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());
        const request = gameService.makeGuess(MONSTER_CODE_RATHALOS);

        await expect(request).rejects.toBeInstanceOf(UnexpectedApiError);
        await expect(request).rejects.toMatchObject({ httpStatus: 400 });
        expect(useGameStore().game?.guesses).toHaveLength(0);
    });

    it('refuses to guess without a game in the store, before any request', async () => {
        // fresh store with no game; no handler registered, so any request would fail the test
        setActivePinia(createPinia());
        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());

        await expect(gameService.makeGuess(MONSTER_CODE_RATHALOS)).rejects.toBeInstanceOf(
            GameNotSetError,
        );
        expect(useGameStore().isGameNull).toBe(true);
    });
});

describe('UnlimitedGameService — resuming a game (integration)', () => {
    beforeEach(() => {
        setActivePinia(createPinia());
        deleteCookie(CookieKeys.CURRENT_UNLIMITED_GAME);
    });

    it('requests the correct game id and method in the URL', async () => {
        let capturedMethod: string | null = null;
        let capturedGameId: string | undefined;
        server.use(
            http.get('*/game/unlimited/resume/:gameId', ({ request, params }) => {
                capturedMethod = request.method;
                capturedGameId = params.gameId as string;
                return HttpResponse.json(buildGameStateResponse({ gameId: SHAPE_TEST_GAME_ID }));
            }),
        );

        await new UnlimitedGameService(new UnlimitedGameApi(), useGameStore()).resumeGame(
            SHAPE_TEST_GAME_ID,
        );

        expect(capturedMethod).toBe('GET');
        expect(capturedGameId).toBe(SHAPE_TEST_GAME_ID);
    });

    it('resumes an ongoing game and reflects it in the store', async () => {
        server.use(
            http.get('*/game/unlimited/resume/:gameId', ({ params }) => {
                return HttpResponse.json(
                    buildGameStateResponse({
                        gameId: params.gameId as string,
                        gameMode: GameModes.Unlimited,
                    }),
                );
            }),
        );

        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());

        const isGameSet = await gameService.resumeGame(EXISTING_GAME_ID);

        expect(isGameSet).toBe(true);
        expect(useGameStore().game).toMatchObject({
            gameId: EXISTING_GAME_ID,
            gameMode: GameModes.Unlimited,
        });
    });

    it('does not set the cookie on resume, so its lifetime keeps counting from the game start', async () => {
        server.use(
            http.get('*/game/unlimited/resume/:gameId', ({ params }) => {
                return HttpResponse.json(
                    buildGameStateResponse({
                        gameId: params.gameId as string,
                        gameMode: GameModes.Unlimited,
                    }),
                );
            }),
        );

        const isGameSet = await new UnlimitedGameService(
            new UnlimitedGameApi(),
            useGameStore(),
        ).resumeGame(EXISTING_GAME_ID);

        // the cookie was cleared in beforeEach: a resume must not (re)write it
        expect(isGameSet).toBe(true);
        expect(getCookie(CookieKeys.CURRENT_UNLIMITED_GAME)).toBeUndefined();
    });

    it('returns true and loads an already-finished game into the store', async () => {
        server.use(
            http.get('*/game/unlimited/resume/:gameId', () => {
                return HttpResponse.json(
                    buildGameStateResponse({
                        gameId: EXISTING_GAME_ID,
                        state: GameStates.Win,
                        gameMode: GameModes.Unlimited,
                    }),
                );
            }),
        );

        const isGameSet = await new UnlimitedGameService(
            new UnlimitedGameApi(),
            useGameStore(),
        ).resumeGame(EXISTING_GAME_ID);

        expect(isGameSet).toBe(true);
        expect(useGameStore().game?.state).toBe(GameStates.Win);
    });

    it('returns false and leaves the store empty when the backend has no matching game', async () => {
        server.use(
            http.get(
                '*/game/unlimited/resume/:gameId',
                () => new HttpResponse(null, { status: 404 }),
            ),
        );

        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());

        const isGameSet = await gameService.resumeGame(EXISTING_GAME_ID);

        expect(isGameSet).toBe(false);
        expect(useGameStore().isGameNull).toBe(true);
        expect(getCookie(CookieKeys.CURRENT_UNLIMITED_GAME)).toBeUndefined();
    });

    it('propagates any other backend error instead of reporting the game as not found', async () => {
        server.use(
            http.get(
                '*/game/unlimited/resume/:gameId',
                () => new HttpResponse(null, { status: 500 }),
            ),
        );

        const gameService = new UnlimitedGameService(new UnlimitedGameApi(), useGameStore());
        const request = gameService.resumeGame(EXISTING_GAME_ID);

        await expect(request).rejects.toBeInstanceOf(UnexpectedApiError);
        await expect(request).rejects.toMatchObject({ httpStatus: 500 });
        expect(useGameStore().isGameNull).toBe(true);
        expect(getCookie(CookieKeys.CURRENT_UNLIMITED_GAME)).toBeUndefined();
    });
});
