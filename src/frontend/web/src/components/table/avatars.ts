// Deterministic avatar URLs using DiceBear v9 (seed-only params to avoid 400s)
const BASE = 'https://api.dicebear.com/9.x';

// 2 ladies (lorelei) + 2 gents (notionists); rotates daily
export const DEALER_AVATARS = [
  `${BASE}/lorelei/svg?seed=DealerSophia&backgroundColor=ffd5dc`,
  `${BASE}/lorelei/svg?seed=DealerLuna&backgroundColor=d4f0ff`,
  `${BASE}/notionists/svg?seed=DealerMarco&backgroundColor=ddffd4`,
  `${BASE}/notionists/svg?seed=DealerAlex&backgroundColor=fff0cc`,
];

const FEMALE_SEEDS = ['Emma', 'Olivia', 'Ava', 'Isabella', 'Mia', 'Charlotte', 'Amelia', 'Harper', 'Evelyn', 'Luna'];
const MALE_SEEDS   = ['Liam', 'Noah', 'Oliver', 'Elijah', 'James', 'Aiden', 'Lucas', 'Mason', 'Ethan', 'Logan'];
const FEMALE_BG    = ['ffd5dc', 'd4f0ff', 'ffe8d4', 'ddffd4', 'f0d4ff', 'fff0cc'];
const MALE_BG      = ['d4e8ff', 'ddffd4', 'd4fff0', 'ffe8d4', 'e8d4ff', 'f0ffcc'];

export function getAvatarUrl(displayName: string, seatNumber: number): string {
  const isFemale = seatNumber % 2 === 0;
  const seeds    = isFemale ? FEMALE_SEEDS : MALE_SEEDS;
  const bgs      = isFemale ? FEMALE_BG : MALE_BG;
  const style    = isFemale ? 'adventurer' : 'avataaars';
  const hash     = Math.abs([...displayName].reduce((a, c) => a * 31 + c.charCodeAt(0), 0));
  const seed     = seeds[hash % seeds.length];
  const bg       = bgs[hash % bgs.length];
  return `${BASE}/${style}/svg?seed=${seed}&backgroundColor=${bg}`;
}

export function getDealerAvatar(): string {
  return DEALER_AVATARS[Math.floor(Date.now() / 86400000) % DEALER_AVATARS.length];
}
