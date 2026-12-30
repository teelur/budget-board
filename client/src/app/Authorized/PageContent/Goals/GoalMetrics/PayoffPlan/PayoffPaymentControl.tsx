import { Group, Stack } from "@mantine/core";
import { Button, BodyText, NumberInput, Slider } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { getCurrencySymbol, SignDisplay } from "~/helpers/currency";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const paymentStep = 25;

interface PayoffPaymentControlProps {
  payment: number;
  savedPayment: number;
  usualPayment: number | null;
  isChanged: boolean;
  isSaving: boolean;
  onChange: (payment: number | null) => void;
  onSave: () => void;
  onReset: () => void;
}

const PayoffPaymentControl = (
  props: PayoffPaymentControlProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { thousandsSeparator, decimalSeparator } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const formatAmount = useSensitiveAmountFormatter();

  // Room to try paying a lot more, without the range moving while dragging.
  const sliderMax = Math.max(
    500,
    Math.ceil(
      Math.max(props.savedPayment, props.usualPayment ?? 0) / paymentStep,
    ) *
      paymentStep *
      3,
    props.payment,
  );

  return (
    <Stack gap="0.5rem" onClick={(e) => e.stopPropagation()}>
      <Group gap="0.5rem" align="flex-end">
        <NumberInput
          size="xs"
          maw={160}
          label={t("monthly_payment")}
          min={0}
          step={paymentStep}
          allowNegative={false}
          prefix={getCurrencySymbol(preferredCurrency)}
          thousandSeparator={thousandsSeparator}
          decimalSeparator={decimalSeparator}
          decimalScale={decimalPlaces}
          value={props.payment}
          onChange={(value) =>
            props.onChange(value === "" ? null : Number(value))
          }
        />
        {props.isChanged && (
          <>
            <Button
              variant="filled"
              color="primary"
              size="xs"
              loading={props.isSaving}
              disabled={props.payment <= 0}
              onClick={props.onSave}
            >
              {t("save_as_goal_payment")}
            </Button>
            <Button
              variant="filled"
              color="secondary"
              size="xs"
              onClick={props.onReset}
            >
              {t("reset")}
            </Button>
          </>
        )}
      </Group>
      <Slider
        ariaLabel={t("monthly_payment")}
        min={0}
        max={sliderMax}
        step={paymentStep}
        value={props.payment}
        onChange={props.onChange}
        formatValue={(value) =>
          formatAmount(value, SignDisplay.Auto, undefined, 0)
        }
      />
      {props.usualPayment !== null && (
        <BodyText tone="secondary" size="sm">
          {t("payoff_usual_payment", {
            amount: formatAmount(
              props.usualPayment,
              SignDisplay.Auto,
              undefined,
              0,
            ),
          })}
        </BodyText>
      )}
    </Stack>
  );
};

export default PayoffPaymentControl;
