export const APP_REPOSITORY = "teelur/budget-board";

export type AppBuildChannel = "stable" | "dev";

export interface IAppBuildInfo {
  channel: AppBuildChannel;
  version: string;
  normalizedVersion: string;
}

const stableVersionPattern = /^v?(\d+)\.(\d+)\.(\d+)$/i;
const devVersionPattern = /^sha-([0-9a-f]{7,40})$/i;

export const getAppBuildInfo = (
  version: string | undefined,
): IAppBuildInfo | null => {
  if (!version) {
    return null;
  }

  const stableMatch = version.trim().match(stableVersionPattern);
  if (stableMatch) {
    return {
      channel: "stable",
      version: version.trim(),
      normalizedVersion: stableMatch.slice(1).join("."),
    };
  }

  const devMatch = version.trim().match(devVersionPattern);
  if (devMatch) {
    return {
      channel: "dev",
      version: version.trim(),
      normalizedVersion: devMatch[1]?.toLowerCase() ?? "",
    };
  }

  return null;
};
