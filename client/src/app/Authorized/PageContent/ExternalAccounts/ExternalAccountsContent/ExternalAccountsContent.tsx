import { Stack } from "@mantine/core";
import React from "react";
import SimpleFinAccountsContent from "./SimpleFinAccountsContent/SimpleFinAccontsContent";
import LunchFlowAccountsContent from "./LunchFlowAccountsContent/LunchFlowAccountsContent";
import { Divider } from "@teelur/budget-board-ui";

const ExternalAccountsContent = (): React.ReactNode => {
  return (
    <Stack p={0} gap="0.75rem">
      <SimpleFinAccountsContent />
      <Divider />
      <LunchFlowAccountsContent />
    </Stack>
  );
};

export default ExternalAccountsContent;
