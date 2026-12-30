import { Group, Stack } from "@mantine/core";
import { AmountText, BodyText, Card } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import type { IInboxNotificationTransactionSummary } from "~/models/inboxNotification";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { usePrivacyMode } from "~/providers/PrivacyModeProvider/PrivacyModeProvider";
import classes from "./TransactionNotificationDetails.module.css";

interface TransactionNotificationDetailsProps {
  summary: IInboxNotificationTransactionSummary;
}

const TransactionNotificationDetails = ({
  summary,
}: TransactionNotificationDetailsProps): React.ReactNode => {
  const { t } = useTranslation();
  const { intlLocale } = useLocale();
  const { isPrivacyModeEnabled } = usePrivacyMode();

  return (
    <Stack gap="0.25rem" className={classes.container}>
      <ul className={classes.list}>
        {summary.items.map((item, index) => (
          <Card
            component="li"
            surface="sunken"
            py="0.25rem"
            px="0.5rem"
            key={`${item.date}-${item.merchant}-${item.amount}-${index}`}
          >
            <Group gap="0.75rem" wrap="nowrap">
              <div className={classes.identity}>
                <BodyText size="sm" tone="primary" fw={500} lineClamp={1}>
                  {item.merchant}
                </BodyText>
                <Group gap="0.35rem" wrap="nowrap">
                  <BodyText size="xs" tone="muted">
                    {item.displayDate}
                  </BodyText>
                  <span className={classes.separator} aria-hidden="true" />
                  <BodyText size="xs" tone="muted" lineClamp={1}>
                    {item.category}
                  </BodyText>
                </Group>
              </div>
              <AmountText
                amount={item.amount}
                currency={summary.currency}
                decimalPlaces={summary.decimalPlaces}
                isSensitive={isPrivacyModeEnabled}
                locale={intlLocale}
                signDisplay="always"
                size="sm"
                className={classes.amount}
              />
            </Group>
          </Card>
        ))}
      </ul>
      {summary.omittedCount > 0 && (
        <BodyText size="xs" tone="muted" fw={500}>
          {t("notification_more_transactions", {
            count: summary.omittedCount,
          })}
        </BodyText>
      )}
    </Stack>
  );
};

export default TransactionNotificationDetails;
