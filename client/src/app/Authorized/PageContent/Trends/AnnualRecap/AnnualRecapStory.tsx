import { Group, Stack, useComputedColorScheme } from "@mantine/core";
import {
  budgetBoardColors,
  BodyText,
  Button,
  HeadingText,
  Progress,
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
  categories: ICategoryResponse[];
}

const AnnualRecapStory = ({
  stats,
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
        formatMonth: (month) =>
          dayjs(stats.asOfDate)
            .month(month - 1)
            .format("MMMM"),
      }),
    [
      dayjs,
      dateFormat,
      formatAmount,
      formatCategory,
      formatCount,
      formatOptionalAmount,
      formatText,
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

  const activeSlide = slides[activeSlideIndex]!;
  const isLastSlide = activeSlideIndex === slides.length - 1;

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
          value={((activeSlideIndex + 1) / slides.length) * 100}
          size="sm"
        />
        <AnnualRecapStoryCard
          title={activeSlide.title}
          description={activeSlide.description}
          metrics={activeSlide.metrics}
        />
        <Group justify="space-between">
          <Button
            size="sm"
            color="contrast"
            variant="outline"
            leftSection={<ArrowLeftIcon size="1rem" />}
            disabled={activeSlideIndex === 0}
            onClick={() =>
              setActiveSlideIndex((index) => Math.max(index - 1, 0))
            }
          >
            {t("annual_recap_previous")}
          </Button>
          <BodyText tone="muted" size="xs" fw={500}>
            {t("annual_recap_slide_count", {
              current: activeSlideIndex + 1,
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
              setActiveSlideIndex((index) =>
                isLastSlide ? 0 : Math.min(index + 1, slides.length - 1),
              )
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
