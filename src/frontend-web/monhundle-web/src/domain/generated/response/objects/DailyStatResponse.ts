/**
 * AUTO-GENERATED from the backend OpenAPI contract. Do not edit by hand.
 */

import type { DailyCommunityStatsDTO } from '../../models/DailyCommunityStatsDTO';
export interface DailyStatResponse {
    day: string;
    playerTries: number;
    community: DailyCommunityStatsDTO | null;
}
