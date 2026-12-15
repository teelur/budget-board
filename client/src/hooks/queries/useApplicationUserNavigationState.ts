import { isAxiosError } from "axios";
import { useApplicationUserQuery } from "~/hooks/queries/useApplicationUserQuery";
import { useApplicationUserRecoveryStateQuery } from "~/hooks/queries/useApplicationUserRecoveryStateQuery";

export const useApplicationUserNavigationState = () => {
  const applicationUserQuery = useApplicationUserQuery();
  const shouldReadRecoveryState =
    !applicationUserQuery.data &&
    applicationUserQuery.isError &&
    isAxiosError(applicationUserQuery.error) &&
    applicationUserQuery.error.response?.status === 503;
  const recoveryStateQuery = useApplicationUserRecoveryStateQuery(
    shouldReadRecoveryState,
  );
  const recoveryState =
    shouldReadRecoveryState &&
    recoveryStateQuery.isSuccess &&
    !recoveryStateQuery.isFetching
      ? recoveryStateQuery.data
      : undefined;

  return {
    username: applicationUserQuery.data
      ? applicationUserQuery.data.username
      : recoveryState?.username,
    isSuperuser: applicationUserQuery.data
      ? applicationUserQuery.data.isSuperuser
      : (recoveryState?.isSuperuser ?? false),
  };
};
