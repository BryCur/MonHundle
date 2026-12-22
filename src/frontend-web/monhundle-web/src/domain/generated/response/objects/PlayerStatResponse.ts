/**
 * AUTO-GENERATED from the backend OpenAPI contract. Do not edit by hand.
 */

import type { FavouriteOpeningDTO } from '../../models/FavouriteOpeningDTO';
import type { GameModes } from '../../enum/GameModes';
import type { TriesCountDTO } from '../../models/TriesCountDTO';
export interface PlayerStatResponse {
    gameMode: GameModes;
    finishedGamesCount: number;
    winsCount: number;
    winRate: number | null;
    currentStreak: number | null;
    bestStreak: number | null;
    winsByTry: TriesCountDTO[];
    favouriteOpening: FavouriteOpeningDTO | null;
}
