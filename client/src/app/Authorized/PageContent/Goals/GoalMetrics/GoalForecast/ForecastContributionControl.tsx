import { Group, Stack } from "@mantine/core";
import { Button, BodyText, NumberInput, Slider } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { getCurrencySymbol, SignDisplay } from "~/helpers/currency";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

const contributionStep = 25;

interface ForecastContributionControlProps {
  isDebt: boolean;
  contribution: number;
  savedContribution: number;
  usualContribution: number | null;
  isChanged: boolean;
  isSaving: boolean;
  onChange: (contribution: number | null) => void;
  onSave: () => void;
  onReset: () => void;
}

const ForecastContributionControl = (
  props: ForecastContributionControlProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { thousandsSeparator, decimalSeparator } = useLocale();
  const { preferredCurrency, decimalPlaces } = useUserSettings();
  const formatAmount = useSensitiveAmountFormatter();

  const label = props.isDebt ? t("monthly_payment") : t("monthly_contribution");

  // Room to try putting in a lot more, without the range moving while dragging.
  const sliderMax = Math.max(
    500,
    Math.ceil(
      Math.max(props.savedContribution, props.usualContribution ?? 0) /
        contributionStep,
    ) *
      contributionStep *
      3,
    props.contribution,
  );

  return (
    <Stack gap="0.5rem" onClick={(e) => e.stopPropagation()}>
      <Group gap="0.5rem" align="flex-end">
        <NumberInput
          size="xs"
          maw={160}
          label={label}
          min={0}
          step={contributionStep}
          allowNegative={false}
          prefix={getCurrencySymbol(preferredCurrency)}
          thousandSeparator={thousandsSeparator}
          decimalSeparator={decimalSeparator}
          decimalScale={decimalPlaces}
          value={props.contribution}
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
              disabled={props.contribution <= 0}
              onClick={props.onSave}
            >
              {props.isDebt
                ? t("save_as_goal_payment")
                : t("save_as_goal_contribution")}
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
        ariaLabel={label}
        min={0}
        max={sliderMax}
        step={contributionStep}
        value={props.contribution}
        onChange={props.onChange}
        formatValue={(value) =>
          formatAmount(value, SignDisplay.Auto, undefined, 0)
        }
      />
      {props.usualContribution !== null && (
        <BodyText tone="secondary" size="sm">
          {t(
            props.isDebt
              ? "payoff_usual_payment"
              : "savings_usual_contribution",
            {
              amount: formatAmount(
                props.usualContribution,
                SignDisplay.Auto,
                undefined,
                0,
              ),
            },
          )}
        </BodyText>
      )}
    </Stack>
  );
};

export default ForecastContributionControl;
