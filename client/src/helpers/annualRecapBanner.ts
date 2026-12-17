import { isAnnualRecapAvailable } from "./annualRecap.ts";

export const getAnnualRecapBannerStorageKeys = (year: number) => ({
  dismissedForSession: `budget-board:annual-recap:dismissed:${year}`,
  dismissedPermanently: `budget-board:annual-recap:never-show:${year}`,
});

export const shouldShowAnnualRecapBanner = (
  date: Date,
  dismissedForSession: boolean,
  dismissedPermanently: boolean,
): boolean =>
  isAnnualRecapAvailable(date) && !dismissedForSession && !dismissedPermanently;
