import { Group, Stack, useComputedColorScheme } from "@mantine/core";
import {
  budgetBoardColors,
  BodyText,
  Button,
  HeadingText,
  NetCashFlowChart,
  Progress,
  budgetBoardTypography,
} from "@teelur/budget-board-ui";
import {
  ArrowLeftIcon,
  ArrowRightIcon,
  DownloadIcon,
  RotateCcwIcon,
} from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import { getFormattedCategoryValue } from "~/helpers/category";
import { buildAnnualRecapPresentation } from "~/helpers/annualRecapPresentation";
import { downloadAnnualRecapImage } from "~/helpers/annualRecapExport";
import type { AnnualRecapStats } from "~/helpers/annualRecap";
import { formatSensitiveText } from "~/helpers/privacy";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import type { ICategoryResponse } from "~/models/category";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import AnnualRecapStoryCard from "./AnnualRecapStoryCard";

interface AnnualRecapStoryProps {
  stats: AnnualRecapStats;
  previousYearStats: AnnualRecapStats;
  categories: ICategoryResponse[];
}

const AnnualRecapStory = ({
  stats,
  previousYearStats,
  categories,
}: AnnualRecapStoryProps): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, dateFormat, intlLocale } = useLocale();
  const formatAmount = useSensitiveAmountFormatter();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const colorScheme = useComputedColorScheme("dark");
  const [activeSlideIndex, setActiveSlideIndex] = React.useState(0);
  const [isDownloading, setIsDownloading] = React.useState(false);

  const formatText = React.useCallback(
    (value: string) => formatSensitiveText(value, isPrivacyModeEnabled),
    [isPrivacyModeEnabled],
  );
  const formatCount = React.useCallback(
    (value: number) => new Intl.NumberFormat(intlLocale).format(value),
    [intlLocale],
  );
  const formatCategory = React.useCallback(
    (value: string) =>
      value ? getFormattedCategoryValue(value, categories) : t("uncategorized"),
    [categories, t],
  );
  const formatOptionalAmount = React.useCallback(
    (value: number | null) =>
      value === null
        ? t("annual_recap_history_unavailable")
        : formatAmount(value),
    [formatAmount, t],
  );
  const formatMonth = React.useCallback(
    (month: number) =>
      dayjs(stats.asOfDate)
        .month(month - 1)
        .format("MMMM"),
    [dayjs, stats.asOfDate],
  );

  const { slides, imageRows } = React.useMemo(
    () =>
      buildAnnualRecapPresentation({
        stats,
        t,
        formatAmount,
        formatOptionalAmount,
        formatCount,
        formatText,
        formatCategory,
        formatDate: (date) => dayjs(date).format(dateFormat),
        formatMonth,
        previousYearStats,
      }),
    [
      dayjs,
      dateFormat,
      formatAmount,
      formatCategory,
      formatCount,
      formatOptionalAmount,
      formatText,
      formatMonth,
      previousYearStats,
      stats,
      t,
    ],
  );

  const handleDownload = async () => {
    setIsDownloading(true);
    try {
      await downloadAnnualRecapImage({
        year: stats.year,
        title: t("annual_recap_image_title"),
        subtitle: t("annual_recap_image_subtitle", {
          date: dayjs(stats.asOfDate).format(dateFormat),
        }),
        footer: t("annual_recap_image_footer"),
        colors: {
          primary: budgetBoardColors[colorScheme].primary,
          secondary: budgetBoardColors[colorScheme].secondary,
          textInverse: budgetBoardColors[colorScheme].textInverse,
        },
        fonts: {
          body: budgetBoardTypography.body,
          display: budgetBoardTypography.display,
        },
        rows: imageRows,
      });
    } catch {
      showNotification({
        type: NotificationType.Error,
        message: t("annual_recap_image_export_error"),
      });
    } finally {
      setIsDownloading(false);
    }
  };

  const displayedSlideIndex = Math.min(activeSlideIndex, slides.length - 1);
  const activeSlide = slides[displayedSlideIndex]!;
  const isLastSlide = displayedSlideIndex === slides.length - 1;
  const formatChartValue = React.useCallback(
    (value: number) => formatAmount(value),
    [formatAmount],
  );
  const monthlyChart = activeSlide.monthlyActivity ? (
    <NetCashFlowChart
      ariaLabel={t("annual_recap_monthly_chart_aria")}
      data={activeSlide.monthlyActivity.map((activity) => ({
        month: formatMonth(activity.month),
        income: activity.income,
        spending: activity.spending,
        net: activity.netCashFlow,
      }))}
      formatValue={formatChartValue}
      seriesLabels={{
        income: t("income"),
        spending: t("annual_recap_spending"),
        net: t("annual_recap_net_cash_flow"),
      }}
      height={300}
    />
  ) : null;

  return (
    <Stack w="100%" gap="0.75rem">
      <Group justify="space-between" align="center" wrap="wrap">
        <Stack gap={0}>
          <HeadingText level={2} tone="heading">
            {t("year_in_review")}
          </HeadingText>
          <BodyText tone="muted" size="sm">
            {t("annual_recap_data_through", {
              date: dayjs(stats.asOfDate).format(dateFormat),
            })}
          </BodyText>
        </Stack>
        <Button
          size="compact-sm"
          leftSection={<DownloadIcon size="1rem" />}
          loading={isDownloading}
          onClick={handleDownload}
        >
          {t("annual_recap_download_image")}
        </Button>
      </Group>
      <Stack w="100%" maw="56rem" gap="0.5rem">
        <Progress
          ariaLabel={t("annual_recap_story_progress")}
          value={((displayedSlideIndex + 1) / slides.length) * 100}
          size="sm"
        />
        <AnnualRecapStoryCard
          title={activeSlide.title}
          description={activeSlide.description}
          metrics={activeSlide.metrics}
          award={activeSlide.award}
        >
          {monthlyChart}
        </AnnualRecapStoryCard>
        <Group justify="space-between">
          <Button
            size="sm"
            color="contrast"
            variant="outline"
            leftSection={<ArrowLeftIcon size="1rem" />}
            disabled={displayedSlideIndex === 0}
            onClick={() =>
              setActiveSlideIndex(Math.max(displayedSlideIndex - 1, 0))
            }
          >
            {t("annual_recap_previous")}
          </Button>
          <BodyText tone="muted" size="xs" fw={500}>
            {t("annual_recap_slide_count", {
              current: displayedSlideIndex + 1,
              total: slides.length,
            })}
          </BodyText>
          <Button
            size="sm"
            rightSection={
              isLastSlide ? (
                <RotateCcwIcon size="1rem" />
              ) : (
                <ArrowRightIcon size="1rem" />
              )
            }
            onClick={() =>
              setActiveSlideIndex(isLastSlide ? 0 : displayedSlideIndex + 1)
            }
          >
            {isLastSlide ? t("annual_recap_restart") : t("annual_recap_next")}
          </Button>
        </Group>
      </Stack>
    </Stack>
  );
};

export default AnnualRecapStory;
