/**
 * AUTO-GENERATED from the backend OpenAPI contract. Do not edit by hand.
 */

import type { TriesCountDTO } from './TriesCountDTO';
export interface DailyCommunityStatsDTO {
    playerCount: number;
    triesDistribution: TriesCountDTO[];
    percentile: number;
}
