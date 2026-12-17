import React from "react";
import { NotificationType, showNotification } from "~/helpers/notifications";
import { useTranslation } from "react-i18next";
import { IAccountTypeResponse } from "~/models/accountType";
import { defaultGuid } from "~/models/applicationUser";
import { useAccountTypesQuery } from "~/hooks/queries/useAccountTypesQuery";

interface AccountTypeContextType {
  allAccountTypes: IAccountTypeResponse[];
  customAccountTypes: IAccountTypeResponse[];
  isPending: boolean;
  isError: boolean;
}

export const AccountTypeContext = React.createContext<AccountTypeContextType>({
  allAccountTypes: [],
  customAccountTypes: [],
  isPending: false,
  isError: false,
});

interface AccountTypeProviderProps {
  children: React.ReactNode;
}

export const AccountTypeProvider = (props: AccountTypeProviderProps) => {
  const accountTypesQuery = useAccountTypesQuery();
  const { t } = useTranslation();

  React.useEffect(() => {
    if (accountTypesQuery.isError) {
      showNotification({
        type: NotificationType.Error,
        message: t("account_types_query_error"),
      });
    }
  }, [accountTypesQuery.isError, t]);

  const customAccountTypes = React.useMemo(
    () =>
      accountTypesQuery.data
        ? accountTypesQuery.data.filter((type) => type.id !== defaultGuid)
        : [],
    [accountTypesQuery.data],
  );

  const value = React.useMemo(
    () => ({
      allAccountTypes: accountTypesQuery.data ?? [],
      customAccountTypes: customAccountTypes,
      isPending: accountTypesQuery.isPending,
      isError: accountTypesQuery.isError,
    }),
    [
      accountTypesQuery.data,
      accountTypesQuery.isError,
      accountTypesQuery.isPending,
    ],
  );

  return (
    <AccountTypeContext.Provider value={value}>
      {props.children}
    </AccountTypeContext.Provider>
  );
};

export const useAccountTypes = () => React.useContext(AccountTypeContext);
