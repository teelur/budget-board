import React from "react";
import BudgetBoardLogo from "~/assets/logo/budget-board-logo";
import { Stack, Group, useComputedColorScheme } from "@mantine/core";
import Register from "./Register/Register";
import Login from "./Login/Login";
import ResetPassword from "./ResetPassword/ResetPassword";
import RequestPasswordReset from "./RequestPasswordReset/RequestPasswordReset";
import LoginWith2fa from "./LoginWith2fa/LoginWith2fa";
import LoginWithRecovery from "./LoginWithRecovery/LoginWithRecovery";
import { getProjectEnvVariables } from "~/shared/projectEnvVariables";
import { useTranslation } from "react-i18next";
import {
  AppShell,
  AppShellMain,
  BodyText,
  Button,
  Card,
} from "@teelur/budget-board-ui";

export enum LoginCardState {
  Login,
  LoginWith2fa,
  LoginWithRecovery,
  RequestPasswordReset,
  ResetPassword,
  Register,
}

const Welcome = (): React.ReactNode => {
  const [loginCardState, setLoginCardState] = React.useState<LoginCardState>(
    LoginCardState.Login,
  );
  const [userName, setUserName] = React.useState<string>("");
  const [recoveryEmail, setRecoveryEmail] = React.useState<string>("");
  const [userPassword, setUserPassword] = React.useState<string>("");
  const [rememberMe, setRememberMe] = React.useState<boolean>(false);

  const { t } = useTranslation();

  const computedColorScheme = useComputedColorScheme();

  const { envVariables } = getProjectEnvVariables();

  const getCardState = (): React.ReactNode => {
    switch (loginCardState) {
      case LoginCardState.Login:
        return (
          <Login
            setLoginCardState={setLoginCardState}
            setUserName={setUserName}
            setUserPassword={setUserPassword}
            rememberMe={rememberMe}
            setRememberMe={setRememberMe}
          />
        );
      case LoginCardState.LoginWith2fa:
        return (
          <LoginWith2fa
            setLoginCardState={setLoginCardState}
            userName={userName}
            userPassword={userPassword}
            rememberMe={rememberMe}
          />
        );
      case LoginCardState.LoginWithRecovery:
        return (
          <LoginWithRecovery
            setLoginCardState={setLoginCardState}
            userName={userName}
            userPassword={userPassword}
            rememberMe={rememberMe}
          />
        );
      case LoginCardState.ResetPassword:
        return (
          <ResetPassword
            setLoginCardState={setLoginCardState}
            email={recoveryEmail}
          />
        );
      case LoginCardState.RequestPasswordReset:
        return (
          <RequestPasswordReset
            setLoginCardState={setLoginCardState}
            setRecoveryEmail={setRecoveryEmail}
          />
        );
      case LoginCardState.Register:
        return <Register setLoginCardState={setLoginCardState} />;
      default:
        return <>{t("error_occurred_while_loading_message")}</>;
    }
  };

  return (
    <AppShell>
      <AppShellMain>
        <Group w="100%" h="100vh" justify="center">
          <Stack w="500px" maw="100%" align="center">
            <Stack align="center" gap="0.25rem">
              <BodyText component="h6">{t("welcome_to")}</BodyText>
              <BudgetBoardLogo
                width={340}
                darkMode={computedColorScheme === "dark"}
              />
              <BodyText component="p" tone="secondary" size="md">
                {t("a_simple_app_for_managing_monthly_budgets")}
              </BodyText>
            </Stack>
            <Card w="100%" maw={{ base: "95%", sm: "500px" }}>
              {getCardState()}
            </Card>
            {loginCardState !== LoginCardState.Register &&
              envVariables.VITE_DISABLE_NEW_USERS?.toLowerCase() !== "true" &&
              envVariables.VITE_DISABLE_LOCAL_AUTH?.toLowerCase() !==
                "true" && (
                <Group mt="xl" gap="1rem" justify="center">
                  <BodyText component="p" tone="secondary" size="sm">
                    {t("dont_have_an_account")}
                  </BodyText>
                  <Button
                    variant="ghost"
                    size="compact-sm"
                    fw={600}
                    onClick={() => setLoginCardState(LoginCardState.Register)}
                  >
                    {t("register_here")}
                  </Button>
                </Group>
              )}
          </Stack>
        </Group>
      </AppShellMain>
    </AppShell>
  );
};

export default Welcome;
