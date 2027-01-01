import { Group, Stack } from "@mantine/core";
import { BodyText, Skeleton } from "@teelur/budget-board-ui";
import React from "react";
import { IAutomaticRuleResponse } from "~/models/automaticRule";
import AddAutomaticRule from "./AddAutomaticRule/AddAutomaticRule";
import AutomaticRuleCard from "./AutomaticRuleCard/AutomaticRuleCard";
import { useTranslation } from "react-i18next";
import { useAutomaticRulesQuery } from "~/hooks/queries/useAutomaticRulesQuery";
import SettingSectionHeading from "~/components/SettingSectionHeading/SettingSectionHeading";

const AutomaticRules = (): React.ReactNode => {
  const { t } = useTranslation();
  const automaticRuleQuery = useAutomaticRulesQuery();

  const getAutomaticRulesContent = (): React.ReactNode => {
    if (automaticRuleQuery.isPending) {
      return <Skeleton height={46} />;
    }

    if ((automaticRuleQuery.data ?? []).length === 0) {
      return (
        <Group justify="center" p="1rem">
          <BodyText tone="muted" size="sm">
            {t("no_automatic_rules")}
          </BodyText>
        </Group>
      );
    }

    return automaticRuleQuery.data?.map((rule: IAutomaticRuleResponse) => (
      <AutomaticRuleCard key={rule.id} rule={rule} />
    ));
  };

  return (
    <Stack gap="0.5rem">
      <SettingSectionHeading
        title={t("automatic_rules")}
        description={t("automatic_rules_description")}
        action={<AddAutomaticRule />}
      />
      {getAutomaticRulesContent()}
    </Stack>
  );
};

export default AutomaticRules;
