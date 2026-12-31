import { Box, Stack } from "@mantine/core";
import React from "react";
import ExternalAccountsContent from "./ExternalAccountsContent/ExternalAccountsContent";

const ExternalAccounts = (): React.ReactNode => {
  return (
    <Stack w="100%" p="0.5rem">
      <Box maw={800}>
        <ExternalAccountsContent />
      </Box>
    </Stack>
  );
};

export default ExternalAccounts;
