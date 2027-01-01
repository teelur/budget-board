import {
  MantineColorScheme,
  Stack,
  useMantineColorScheme,
} from "@mantine/core";
import { useField } from "@mantine/form";
import {
  Divider,
  LoadingOverlay,
  NumberInput,
  Select,
  TextInput,
} from "@teelur/budget-board-ui";
import React from "react";
import { Trans, useTranslation } from "react-i18next";
import {
  DATE_SEPARATOR_PLACEHOLDER,
  DateFormatItem,
  DateFormats,
  LanguageItem,
  Languages,
} from "~/models/userSettings";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import SettingRow from "~/components/SettingRow/SettingRow";

const SettingsUser = (): React.ReactNode => {
  const currencyField = useField({
    initialValue: "",
  });
  const decimalPlacesField = useField<number>({
    initialValue: 2,
  });
  const languageField = useField({
    initialValue: "",
  });
  const dateFormatField = useField({
    initialValue: "",
  });
  const dateSeparatorField = useField({
    initialValue: "",
  });

  const { t } = useTranslation();
  const {
    preferredCurrency,
    decimalPlaces,
    preferredLanguage,
    preferredDateFormat,
  } = useUserSettings();
  const { colorScheme, setColorScheme } = useMantineColorScheme();
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();

  const darkModeOptions = [
    { label: t("auto"), value: "auto" },
    { label: t("light"), value: "light" },
    { label: t("dark"), value: "dark" },
  ];

  React.useEffect(() => {
    currencyField.setValue(preferredCurrency);
  }, [preferredCurrency]);

  React.useEffect(() => {
    decimalPlacesField.setValue(decimalPlaces);
  }, [decimalPlaces]);

  React.useEffect(() => {
    languageField.setValue(preferredLanguage);
  }, [preferredLanguage]);

  React.useEffect(() => {
    const storedFormat = preferredDateFormat;

    // For simplicity, the dateFormatField will store the format with a placeholder for the separator
    const separatorMatch = storedFormat.match(/^[A-Z]+(.)[A-Z]+\1[A-Z]+$/);
    const separator = separatorMatch ? (separatorMatch[1] ?? "") : "";

    const placeholderFormat = separator
      ? storedFormat.replaceAll(separator, DATE_SEPARATOR_PLACEHOLDER)
      : storedFormat;

    dateFormatField.setValue(placeholderFormat);
    dateSeparatorField.setValue(separator);
  }, [preferredDateFormat]);

  return (
    <Stack gap="0.5rem">
      <LoadingOverlay visible={updateUserSettingsMutation.isPending} />
      <Stack gap="0.75rem">
        <SettingRow
          title={t("appearance_mode")}
          description={t("appearance_mode_description")}
        >
          <Select
            data={darkModeOptions}
            aria-label={t("appearance_mode")}
            value={colorScheme}
            onChange={(value) => setColorScheme(value as MantineColorScheme)}
          />
        </SettingRow>
        <Divider />
        <SettingRow
          title={t("preferred_currency")}
          description={t("preferred_currency_description")}
        >
          <Select
            aria-label={t("preferred_currency")}
            placeholder={t("select_currency")}
            searchable
            nothingFoundMessage={t("no_currencies_found")}
            data={Intl.supportedValuesOf("currency")}
            {...currencyField.getInputProps()}
            onChange={(value) => {
              if (value) {
                updateUserSettingsMutation.mutate({
                  currency: value,
                });
              }
            }}
          />
        </SettingRow>
        <Divider />
        <SettingRow
          title={t("decimal_places")}
          description={t("decimal_places_description")}
        >
          <NumberInput
            aria-label={t("decimal_places")}
            min={0}
            max={3}
            step={1}
            allowDecimal={false}
            allowNegative={false}
            {...decimalPlacesField.getInputProps()}
            onChange={(value) => {
              if (typeof value === "number" && Number.isInteger(value)) {
                decimalPlacesField.setValue(value);
                updateUserSettingsMutation.mutate({ decimalPlaces: value });
              }
            }}
          />
        </SettingRow>
        <Divider />
        <SettingRow
          title={t("preferred_language")}
          description={
            <Trans
              i18nKey="preferred_language_description"
              components={[
                <a
                  key="link"
                  href="https://hosted.weblate.org/engage/budget-board/"
                  target="_blank"
                  rel="noopener noreferrer"
                  style={{
                    color: "inherit",
                    textDecoration: "underline",
                  }}
                />,
              ]}
            />
          }
        >
          <Select
            aria-label={t("preferred_language")}
            placeholder={t("select_your_preferred_language")}
            data={Languages.map((lang: LanguageItem) => ({
              value: lang.value,
              label: t(lang.label),
            }))}
            {...languageField.getInputProps()}
            onChange={(value) => {
              if (value) {
                updateUserSettingsMutation.mutate({
                  language: value,
                });
              }
            }}
          />
        </SettingRow>
        <Divider />
        <SettingRow
          title={t("preferred_date_format")}
          description={t("preferred_date_format_description")}
        >
          <Select
            aria-label={t("preferred_date_format")}
            placeholder={t("select_your_preferred_date_format")}
            data={DateFormats.map((dateFormatItem: DateFormatItem) => ({
              value: dateFormatItem.value,
              label: t(dateFormatItem.label, {
                separator:
                  dateSeparatorField.getValue()?.length > 0
                    ? dateSeparatorField.getValue()
                    : " ",
              }),
            }))}
            {...dateFormatField.getInputProps()}
            onChange={(value) => {
              if (value === "default") {
                dateSeparatorField.setValue("");
              }
              if (value) {
                updateUserSettingsMutation.mutate({
                  dateFormat: value.replaceAll(
                    DATE_SEPARATOR_PLACEHOLDER,
                    dateSeparatorField.getValue() || " ",
                  ),
                });
              }
            }}
          />
        </SettingRow>
        {dateFormatField.getValue() !== DateFormats.at(0)?.value && (
          <>
            <SettingRow
              title={t("date_separator")}
              description={t("date_separator_description")}
            >
              <TextInput
                aria-label={t("date_separator")}
                {...dateSeparatorField.getInputProps()}
                onChange={(event) => {
                  const value = event.currentTarget.value;
                  // Only allow non-alphanumeric characters
                  if (!value || /^[^a-zA-Z0-9]$/.test(value)) {
                    dateSeparatorField.setValue(value);
                  }
                }}
                onBlur={() =>
                  updateUserSettingsMutation.mutate({
                    dateFormat: dateFormatField
                      .getValue()
                      .replaceAll(
                        DATE_SEPARATOR_PLACEHOLDER,
                        dateSeparatorField.getValue() || " ",
                      ),
                  })
                }
                maxLength={1}
              />
            </SettingRow>
          </>
        )}
      </Stack>
    </Stack>
  );
};

export default SettingsUser;
