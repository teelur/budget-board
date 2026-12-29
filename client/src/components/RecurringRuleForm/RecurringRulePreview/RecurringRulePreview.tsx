import { Group, Stack } from "@mantine/core";
import { AmountText, BodyText, Card, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import RecurringAmountRange from "~/components/RecurringAmountRange/RecurringAmountRange";
import { translateAxiosError } from "~/helpers/requests";
import { useRecurringRulePreviewQuery } from "~/hooks/queries/useRecurringRulePreviewQuery";
import {
  IRecurringRulePreviewRequest,
  RecurringAmountModes,
} from "~/models/recurringRule";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const SHOWN_MATCH_COUNT = 3;

interface RecurringRulePreviewProps {
  /** The rule as it would be saved, or null while it is incomplete. */
  rule: IRecurringRulePreviewRequest | null;
  upcomingDates: string[];
}

const RecurringRulePreview = (
  props: RecurringRulePreviewProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs, longDateFormat, intlLocale } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const { isPrivacyModeEnabled } = usePrivacyMode();
  const {
    data: preview,
    error,
    isOutdated,
  } = useRecurringRulePreviewQuery(props.rule);

  const renderAmount = (amount: number): React.ReactNode => (
    <AmountText
      amount={amount}
      size="sm"
      disableStatusColor
      isSensitive={isPrivacyModeEnabled}
      locale={intlLocale}
      currency={preferredCurrency}
      decimalPlaces={decimalPlaces}
    />
  );

  const renderMatches = (rule: IRecurringRulePreviewRequest) => {
    if (error) {
      return (
        <BodyText tone="secondary" size="sm">
          {translateAxiosError(error)}
        </BodyText>
      );
    }
    if (!preview) {
      return <Skeleton height={40} />;
    }

    const clearMatches = preview.matches.filter((match) => match.isClearMatch);
    const reviewCount = preview.matches.length - clearMatches.length;
    const linkedCount =
      clearMatches.length + (rule.id ? 0 : (rule.transactionIDs?.length ?? 0));

    return (
      <>
        {rule.amountMode === RecurringAmountModes.Automatic && (
          <Group gap="0.25rem 0.5rem">
            <BodyText tone="secondary" size="sm">
              {t("recurring_estimate")}
            </BodyText>
            {renderAmount(preview.estimatedAmount)}
            <RecurringAmountRange range={preview} />
          </Group>
        )}
        {rule.isActive && (
          <Stack gap="0.25rem">
            <BodyText tone="secondary" size="sm">
              {linkedCount === 0
                ? t("recurring_preview_no_matches")
                : t(
                    rule.id
                      ? "recurring_preview_unlinked_matches"
                      : "recurring_preview_linked_matches",
                    { count: linkedCount },
                  )}
            </BodyText>
            {clearMatches.slice(0, SHOWN_MATCH_COUNT).map((match) => (
              <Group
                key={match.transactionID}
                justify="space-between"
                wrap="nowrap"
              >
                <BodyText tone="muted" size="sm">
                  {dayjs(match.date).format(longDateFormat)} ·{" "}
                  {match.merchantName || t("no_merchant")}
                </BodyText>
                {renderAmount(match.amount)}
              </Group>
            ))}
            {reviewCount > 0 && (
              <BodyText tone="secondary" size="sm">
                {t("recurring_preview_review_matches", { count: reviewCount })}
              </BodyText>
            )}
          </Stack>
        )}
      </>
    );
  };

  return (
    <Card>
      <Stack gap="0.5rem" aria-live="polite" aria-busy={isOutdated}>
        <BodyText tone="primary" size="sm" fw={600}>
          {t("recurring_preview")}
        </BodyText>
        {props.upcomingDates.length > 0 && (
          <BodyText tone="secondary" size="sm">
            {t("recurring_preview_dates", {
              dates: props.upcomingDates
                .map((date) => dayjs(date).format(longDateFormat))
                .join(" · "),
            })}
          </BodyText>
        )}
        {props.rule ? (
          // An outdated result only holds the space, so the buttons below do not jump.
          <Skeleton visible={isOutdated}>
            <Stack gap="0.5rem" aria-hidden={isOutdated}>
              {renderMatches(props.rule)}
            </Stack>
          </Skeleton>
        ) : (
          <BodyText tone="muted" size="sm">
            {t("recurring_preview_incomplete")}
          </BodyText>
        )}
      </Stack>
    </Card>
  );
};

export default RecurringRulePreview;
