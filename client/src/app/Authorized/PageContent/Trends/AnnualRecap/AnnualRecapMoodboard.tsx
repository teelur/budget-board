import {
  Box,
  Group,
  SimpleGrid,
  Stack,
  useComputedColorScheme,
} from "@mantine/core";
import {
  BodyText,
  budgetBoardColors,
  Card,
  HeadingText,
} from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { getAnnualRecapCashFlowIntensity } from "~/helpers/annualRecap";
import type { AnnualRecapMonthlyActivity } from "~/helpers/annualRecap";
import classes from "./AnnualRecapMoodboard.module.css";

interface AnnualRecapMoodboardProps {
  months: AnnualRecapMonthlyActivity[];
  formatMonth: (month: number) => string;
  formatAmount: (amount: number) => string;
}

const getHeatmapColor = (
  netCashFlow: number,
  intensity: number,
  colorScheme: "light" | "dark",
  colors: (typeof budgetBoardColors)[keyof typeof budgetBoardColors],
): string => {
  const surface = `var(--bb-color-surface, ${colors.surface})`;
  const text = `var(--bb-color-text-primary, ${colors.textPrimary})`;
  const neutral =
    colorScheme === "dark"
      ? `color-mix(in srgb, ${text} 75%, ${surface})`
      : `color-mix(in srgb, ${surface} 75%, ${text})`;
  if (intensity === 0) {
    return neutral;
  }

  const tone =
    netCashFlow < 0
      ? `var(--bb-color-error, ${colors.error})`
      : `var(--bb-color-success, ${colors.success})`;
  return `color-mix(in srgb, ${tone} ${intensity * 100}%, ${neutral})`;
};

const AnnualRecapMoodboard = ({
  months,
  formatMonth,
  formatAmount,
}: AnnualRecapMoodboardProps): React.ReactNode => {
  const { t } = useTranslation();
  const colorScheme = useComputedColorScheme("dark");
  const colors = budgetBoardColors[colorScheme];
  const largestAbsoluteMonthlyCashFlow = Math.max(
    0,
    ...months.map((month) => Math.abs(month.netCashFlow)),
  );
  const legendItems = [
    { netCashFlow: -1, intensity: 1 },
    { netCashFlow: -1, intensity: 0.5 },
    { netCashFlow: 0, intensity: 0 },
    { netCashFlow: 1, intensity: 0.5 },
    { netCashFlow: 1, intensity: 1 },
  ];

  return (
    <Stack gap="sm">
      <SimpleGrid
        cols={{ base: 2, sm: 3, md: 4 }}
        spacing="sm"
        role="list"
        aria-label={t("annual_recap_moodboard_heatmap_aria")}
      >
        {months.map((month) => {
          const intensity = getAnnualRecapCashFlowIntensity(
            month.netCashFlow,
            largestAbsoluteMonthlyCashFlow,
          );
          const monthName = formatMonth(month.month);
          const amount = formatAmount(month.netCashFlow);

          return (
            <Card
              key={month.month}
              className={classes.monthCell}
              role="listitem"
              aria-label={t("annual_recap_moodboard_month_cash_flow", {
                month: monthName,
                amount,
              })}
              surface="sunken"
              p="sm"
            >
              <Stack gap="xs">
                <Box
                  className={classes.heatmapSwatch}
                  aria-hidden="true"
                  style={{
                    backgroundColor: getHeatmapColor(
                      month.netCashFlow,
                      intensity,
                      colorScheme,
                      colors,
                    ),
                  }}
                />
                <Group justify="space-between" align="center" wrap="wrap">
                  <HeadingText level={5}>{monthName}</HeadingText>
                  <BodyText size="sm" fw={700}>
                    {amount}
                  </BodyText>
                </Group>
              </Stack>
            </Card>
          );
        })}
      </SimpleGrid>
      <Group
        justify="space-between"
        gap="xs"
        wrap="wrap"
        role="img"
        aria-label={t("annual_recap_moodboard_heatmap_legend")}
      >
        <BodyText tone="muted" size="xs">
          {t("annual_recap_moodboard_heatmap_deficit")}
        </BodyText>
        <Group gap="xs" aria-hidden="true">
          {legendItems.map((item, index) => (
            <Box
              key={index}
              className={classes.legendSwatch}
              style={{
                backgroundColor: getHeatmapColor(
                  item.netCashFlow,
                  item.intensity,
                  colorScheme,
                  colors,
                ),
              }}
            />
          ))}
        </Group>
        <BodyText tone="muted" size="xs">
          {t("annual_recap_moodboard_heatmap_surplus")}
        </BodyText>
      </Group>
    </Stack>
  );
};

export default AnnualRecapMoodboard;
