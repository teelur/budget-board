import { Group, Stack } from "@mantine/core";
import { NumberInput, Select } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import {
  getRecurringSchedule,
  RecurringSchedule,
  recurringScheduleCadences,
  RecurringSchedules,
} from "~/helpers/recurringRuleForm";
import {
  createRecurringCadence,
  getRecurringCadenceIntervalMaximum,
} from "~/helpers/recurringRules";
import {
  IRecurringCadence,
  RecurringCadenceMode,
  RecurringCadenceModes,
  RecurringCadenceUnit,
  RecurringCadenceUnits,
} from "~/models/recurringRule";

interface RecurringScheduleFieldsProps {
  cadence: IRecurringCadence;
  onChange: (cadence: IRecurringCadence) => void;
  error?: React.ReactNode;
}

const RecurringScheduleFields = (
  props: RecurringScheduleFieldsProps,
): React.ReactNode => {
  const { t } = useTranslation();
  // Custom stays selected even while its values happen to equal a plain choice.
  const [schedule, setSchedule] = React.useState<RecurringSchedule>(() =>
    getRecurringSchedule(props.cadence),
  );

  const mode = props.cadence.mode ?? RecurringCadenceModes.Interval;
  const isPerUnit = mode === RecurringCadenceModes.PerUnit;

  return (
    <Stack gap="0.5rem">
      <Select
        label={t("recurring_how_often")}
        data={[
          { value: RecurringSchedules.Weekly, label: t("recurring_weekly") },
          {
            value: RecurringSchedules.EveryTwoWeeks,
            label: t("recurring_every_two_weeks"),
          },
          {
            value: RecurringSchedules.TwiceAMonth,
            label: t("recurring_twice_a_month"),
          },
          { value: RecurringSchedules.Monthly, label: t("recurring_monthly") },
          {
            value: RecurringSchedules.Quarterly,
            label: t("recurring_quarterly"),
          },
          { value: RecurringSchedules.Yearly, label: t("recurring_yearly") },
          { value: RecurringSchedules.Custom, label: t("recurring_custom") },
        ]}
        value={schedule}
        allowDeselect={false}
        onChange={(value) => {
          if (!value) {
            return;
          }
          const selected = value as RecurringSchedule;
          setSchedule(selected);
          if (selected !== RecurringSchedules.Custom) {
            props.onChange(recurringScheduleCadences[selected]);
          }
        }}
      />
      {schedule === RecurringSchedules.Custom && (
        <>
          <Select
            label={t("recurring_cadence_mode")}
            data={[
              {
                value: RecurringCadenceModes.Interval,
                label: t("recurring_cadence_mode_interval"),
              },
              {
                value: RecurringCadenceModes.PerUnit,
                label: t("recurring_cadence_mode_per_unit"),
              },
            ]}
            value={mode}
            allowDeselect={false}
            onChange={(value) =>
              value &&
              props.onChange(
                createRecurringCadence(
                  props.cadence.unit,
                  props.cadence.interval,
                  value as RecurringCadenceMode,
                ),
              )
            }
          />
          <Group grow align="flex-start">
            <NumberInput
              label={t(
                isPerUnit ? "recurring_occurrences" : "recurring_interval",
              )}
              min={1}
              max={getRecurringCadenceIntervalMaximum(props.cadence.unit, mode)}
              allowDecimal={false}
              allowNegative={false}
              value={props.cadence.interval || ""}
              error={props.error}
              onChange={(value) =>
                props.onChange(
                  createRecurringCadence(
                    props.cadence.unit,
                    Number(value),
                    mode,
                  ),
                )
              }
            />
            <Select
              label={t("recurring_cadence")}
              data={[
                {
                  value: RecurringCadenceUnits.Day,
                  label: t("recurring_unit_day"),
                },
                {
                  value: RecurringCadenceUnits.Week,
                  label: t("recurring_unit_week"),
                },
                {
                  value: RecurringCadenceUnits.Month,
                  label: t("recurring_unit_month"),
                },
                {
                  value: RecurringCadenceUnits.Year,
                  label: t("recurring_unit_year"),
                },
              ]}
              value={props.cadence.unit}
              allowDeselect={false}
              onChange={(value) =>
                value &&
                props.onChange(
                  createRecurringCadence(
                    value as RecurringCadenceUnit,
                    props.cadence.interval,
                    mode,
                  ),
                )
              }
            />
          </Group>
        </>
      )}
    </Stack>
  );
};

export default RecurringScheduleFields;
