import { Stack } from "@mantine/core";
import React from "react";
import { useTranslation } from "react-i18next";
import AddCategory from "./AddCategory/AddCategory";
import CustomCategoryCards from "./CustomCategoryCards/CustomCategoryCards";
import SettingSectionHeading from "~/components/SettingSectionHeading/SettingSectionHeading";

const CustomCategories = (): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <Stack gap="0.5rem">
      <SettingSectionHeading
        title={t("custom_categories")}
        description={t("custom_categories_description")}
        action={<AddCategory />}
      />
      <CustomCategoryCards />
    </Stack>
  );
};

export default CustomCategories;
