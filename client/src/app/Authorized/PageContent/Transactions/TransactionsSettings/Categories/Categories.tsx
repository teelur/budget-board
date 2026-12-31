import { Stack } from "@mantine/core";
import React from "react";
import DisableBuiltInTransactionCategories from "./DisableBuiltInTransactionCategories/DisableBuiltInTransactionCategories";
import CustomCategories from "./CustomCategories/CustomCategories";
import { Divider } from "@teelur/budget-board-ui";

const Categories = (): React.ReactNode => {
  return (
    <Stack gap="0.75rem">
      <DisableBuiltInTransactionCategories />
      <Divider />
      <CustomCategories />
    </Stack>
  );
};

export default Categories;
