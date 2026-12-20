import "./App.css";
import "@mantine/core/styles.css";
import "@mantine/core/styles/FloatingWindow.css";
import "@mantine/notifications/styles.css";
import "@mantine/notifications/styles.layer.css";
import "@mantine/dates/styles.css";

import { BrowserRouter, Route, Routes } from "react-router";
import {
  createTheme,
  CSSVariablesResolver,
  MantineProvider,
} from "@mantine/core";
import {
  QueryCache,
  QueryClient,
  QueryClientProvider,
} from "@tanstack/react-query";
import {
  notifications,
  Notifications,
  type NotificationData,
} from "@mantine/notifications";
import {
  budgetBoardColors,
  budgetBoardDataColors,
  Notification,
} from "@teelur/budget-board-ui";
import { isAxiosError } from "axios";
import {
  AlertCircle,
  CircleCheckIcon,
  InfoIcon,
  TriangleAlert,
} from "lucide-react";
import i18n from "~/i18n/config";
import { NotificationType, showNotification } from "~/helpers/notifications";
import {
  applicationUserQueryKey,
  translateAxiosError,
} from "~/helpers/requests";

import Welcome from "~/app/Unauthorized/Welcome";
import OidcCallback from "~/app/Unauthorized/OidcCallback/OidcCallback";
import { AuthProvider } from "~/providers/AuthProvider/AuthProvider";
import AuthorizedRoute from "~/providers/AuthProvider/AuthorizedRoute";
import UnauthorizedRoute from "~/providers/AuthProvider/UnauthorizedRoute";
import Authorized from "~/app/Authorized/Authorized";
import { UserSettingsProvider } from "./providers/UserSettingsProvider/UserSettingsProvider";
import { LocaleProvider } from "./providers/LocaleProvider/LocaleProvider";
import { PrivacyModeProvider } from "./providers/PrivacyModeProvider/PrivacyModeProvider";

const notificationStatusConfig = {
  [NotificationType.Error]: {
    icon: AlertCircle,
    titleKey: "error",
    fallbackTitle: "Error",
  },
  [NotificationType.Success]: {
    icon: CircleCheckIcon,
    titleKey: "success",
    fallbackTitle: "Success",
  },
  [NotificationType.Warning]: {
    icon: TriangleAlert,
    titleKey: "warning",
    fallbackTitle: "Warning",
  },
  [NotificationType.Information]: {
    icon: InfoIcon,
    titleKey: "information",
    fallbackTitle: "Information",
  },
} as const;

const renderNotification = (notification: NotificationData) => {
  const notificationType = notification[
    "data-notification-type"
  ] as NotificationType;
  const status =
    notificationStatusConfig[notificationType] ??
    notificationStatusConfig[NotificationType.Information];
  const StatusIcon = status.icon;
  const {
    id,
    message,
    title,
    color,
    icon,
    withCloseButton,
    allowClose,
    autoClose: _autoClose,
    position: _position,
    priority: _priority,
    onClose: _onClose,
    onOpen: _onOpen,
    renderNotification: _renderNotification,
    ...notificationProps
  } = notification;

  return (
    <Notification
      {...notificationProps}
      color={color}
      title={
        title ?? i18n.t(status.titleKey, { defaultValue: status.fallbackTitle })
      }
      icon={icon ?? <StatusIcon size={16} strokeWidth={2.25} />}
      withCloseButton={allowClose === false ? false : withCloseButton}
      onClose={() => {
        if (id) {
          notifications.hide(id);
        }
      }}
    >
      {message}
    </Notification>
  );
};

// Your theme configuration is merged with default theme
const theme = createTheme({
  fontFamily: "IBM Plex Sans Variable, sans-serif",
  headings: {
    fontFamily: "Plus Jakarta Sans Variable, sans-serif",
  },
  defaultRadius: "xs",
  breakpoints: {
    xs: "30em", // 480px
    sm: "48em", // 768px
    md: "62em", // 992px
    lg: "75em", // 1200px
    xl: "90em", // 1440px
    transactionBreakpoint: "750px", // Custom breakpoint for transactions
    editTransactionBreakpoint: "850px", // Custom breakpoint for edit transactions
  },
});

const getDataColorVariables = (
  colors: readonly string[],
): Record<string, string> => {
  const variables: Record<string, string> = {};
  colors.forEach((color, index) => {
    variables[`--bbui-color-data-${index + 1}`] = color;
  });
  return variables;
};

const resolver: CSSVariablesResolver = () => ({
  variables: {},
  light: {
    ...getDataColorVariables(budgetBoardDataColors.light),
    "--bbui-color-page": budgetBoardColors.light.page,
    "--bbui-color-border": budgetBoardColors.light.border,
    "--bbui-color-surface": budgetBoardColors.light.surface,
    "--bbui-color-surface-elevated": budgetBoardColors.light.surfaceElevated,
    "--bbui-color-surface-sunken": budgetBoardColors.light.surfaceSunken,
    "--bbui-color-surface-hover": budgetBoardColors.light.surfaceHover,

    "--bbui-color-text-primary": budgetBoardColors.light.textPrimary,
    "--bbui-color-text-secondary": budgetBoardColors.light.textSecondary,
    "--bbui-color-text-muted": budgetBoardColors.light.textMuted,
    "--bbui-color-text-heading": budgetBoardColors.light.textHeading,
    "--bbui-color-navigation-text-primary":
      budgetBoardColors.light.navigationTextPrimary,

    "--bbui-color-primary": budgetBoardColors.light.primary,
    "--bbui-color-warning": budgetBoardColors.light.warning,
    "--bbui-color-error": budgetBoardColors.light.error,
    "--bbui-color-button-hover": budgetBoardColors.light.buttonHoverBorder,

    "--bbui-color-selection": budgetBoardColors.light.selection,
  },
  dark: {
    ...getDataColorVariables(budgetBoardDataColors.dark),
    "--bbui-color-page": budgetBoardColors.dark.page,
    "--bbui-color-border": budgetBoardColors.dark.border,
    "--bbui-color-surface": budgetBoardColors.dark.surface,
    "--bbui-color-surface-elevated": budgetBoardColors.dark.surfaceElevated,
    "--bbui-color-surface-sunken": budgetBoardColors.dark.surfaceSunken,
    "--bbui-color-surface-hover": budgetBoardColors.dark.surfaceHover,

    "--bbui-color-text-primary": budgetBoardColors.dark.textPrimary,
    "--bbui-color-text-secondary": budgetBoardColors.dark.textSecondary,
    "--bbui-color-text-muted": budgetBoardColors.dark.textMuted,
    "--bbui-color-text-heading": budgetBoardColors.dark.textHeading,
    "--bbui-color-navigation-text-primary":
      budgetBoardColors.dark.navigationTextPrimary,

    "--bbui-color-primary": budgetBoardColors.dark.primary,
    "--bbui-color-warning": budgetBoardColors.dark.warning,
    "--bbui-color-error": budgetBoardColors.dark.error,
    "--bbui-color-button-hover": budgetBoardColors.dark.buttonHoverBorder,

    "--bbui-color-selection": budgetBoardColors.dark.selection,
  },
});

const queryClient = new QueryClient({
  queryCache: new QueryCache({
    onError: (error, query) => {
      if (
        (query.meta as { skipGlobalErrorToast?: boolean } | undefined)
          ?.skipGlobalErrorToast
      ) {
        return;
      }

      if (
        query.queryKey[0] === applicationUserQueryKey &&
        isAxiosError(error) &&
        error.response?.status === 503
      ) {
        return;
      }

      showNotification({
        type: NotificationType.Error,
        message: translateAxiosError(error as any),
      });
    },
  }),
  defaultOptions: {
    queries: {
      staleTime: 30000,
    },
  },
});

function App() {
  return (
    <MantineProvider
      theme={theme}
      cssVariablesResolver={resolver}
      defaultColorScheme="dark"
    >
      <AuthProvider>
        <QueryClientProvider client={queryClient}>
          <Notifications
            layout="stacked"
            limit={5}
            renderNotification={renderNotification}
          />
          <BrowserRouter>
            <Routes>
              <Route
                path="/"
                element={
                  <UnauthorizedRoute>
                    <Welcome />
                  </UnauthorizedRoute>
                }
              />
              <Route path="/oidc-callback" element={<OidcCallback />} />
              <Route
                path="/*"
                element={
                  <AuthorizedRoute>
                    <UserSettingsProvider>
                      <LocaleProvider>
                        <PrivacyModeProvider>
                          <Authorized />
                        </PrivacyModeProvider>
                      </LocaleProvider>
                    </UserSettingsProvider>
                  </AuthorizedRoute>
                }
              />
            </Routes>
          </BrowserRouter>
          {/* <ReactQueryDevtools initialIsOpen={false} /> */}
        </QueryClientProvider>
      </AuthProvider>
    </MantineProvider>
  );
}

export default App;
