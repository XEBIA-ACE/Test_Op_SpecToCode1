"""
src/auth/oauth_client.py

Generic OAuth2 client handler supporting Google and Facebook.

Architecture:
  - OAuthProvider (abstract base): defines the contract every provider must satisfy.
  - GoogleOAuthProvider / FacebookOAuthProvider: concrete implementations.
  - OAuthClientFactory: returns the correct provider by name, making it trivial
    to register additional providers in the future.
  - OAuthUserProfile: a plain dataclass that normalises provider-specific profile
    payloads into (uid, email, name).

Security notes (per constitution.md):
  - Client secrets are read exclusively from environment variables; they are
    never hard-coded or logged.
  - Access tokens and raw provider responses are never written to any logger.
  - Only the minimum required OAuth scopes are requested.
"""

from __future__ import annotations

import logging
import os
from abc import ABC, abstractmethod
from dataclasses import dataclass
from typing import Any, Dict, Optional
from urllib.parse import urlencode

import requests

logger = logging.getLogger(__name__)

# ---------------------------------------------------------------------------
# Data model
# ---------------------------------------------------------------------------


@dataclass(frozen=True)
class OAuthUserProfile:
    """Normalised user profile returned by every provider."""

    uid: str
    email: str
    name: str
    provider: str


# ---------------------------------------------------------------------------
# Abstract base
# ---------------------------------------------------------------------------


class OAuthProvider(ABC):
    """
    Contract that every OAuth2 provider implementation must satisfy.

    Subclasses must implement:
      - authorization_url()  – build the URL that starts the OAuth flow.
      - exchange_code()      – exchange an authorisation code for an access token.
      - get_user_profile()   – fetch minimal user data using an access token.
    """

    # Subclasses declare their provider name here (used for logging context only).
    PROVIDER_NAME: str = "unknown"

    @abstractmethod
    def authorization_url(self, redirect_uri: str, state: Optional[str] = None) -> str:
        """
        Return the provider's authorisation endpoint URL with all required
        query parameters so the user can be redirected to begin the OAuth flow.

        Args:
            redirect_uri: The callback URL registered with the provider.
            state:        An opaque CSRF-protection token (recommended).

        Returns:
            Fully-qualified URL string.
        """

    @abstractmethod
    def exchange_code(self, code: str, redirect_uri: str) -> Dict[str, Any]:
        """
        Exchange an authorisation code for provider tokens.

        Args:
            code:         The authorisation code received in the callback.
            redirect_uri: Must match the URI used in authorization_url().

        Returns:
            Raw token response dict (contains at minimum ``access_token``).
            NOTE: callers must treat this dict as sensitive; do not log it.
        """

    @abstractmethod
    def get_user_profile(self, access_token: str) -> OAuthUserProfile:
        """
        Fetch the authenticated user's minimal profile from the provider.

        Args:
            access_token: A valid access token obtained via exchange_code().

        Returns:
            OAuthUserProfile with uid, email, name, and provider fields.
        """

    # ------------------------------------------------------------------
    # Shared helpers
    # ------------------------------------------------------------------

    def _post_json(self, url: str, payload: Dict[str, Any]) -> Dict[str, Any]:
        """POST *payload* as form-encoded data and return the JSON response."""
        # Payload may contain the client_secret – never log it.
        response = requests.post(url, data=payload, timeout=10)
        response.raise_for_status()
        return response.json()

    def _get_json(self, url: str, params: Dict[str, Any]) -> Dict[str, Any]:
        """GET *url* with *params* and return the JSON response."""
        response = requests.get(url, params=params, timeout=10)
        response.raise_for_status()
        return response.json()


# ---------------------------------------------------------------------------
# Google
# ---------------------------------------------------------------------------


class GoogleOAuthProvider(OAuthProvider):
    """
    OAuth2 provider implementation for Google.

    Required environment variables:
      GOOGLE_CLIENT_ID     – OAuth2 client ID from Google Cloud Console.
      GOOGLE_CLIENT_SECRET – OAuth2 client secret (never logged).

    Scopes requested: openid, email, profile (minimum required).
    """

    PROVIDER_NAME = "google"

    _AUTH_ENDPOINT = "https://accounts.google.com/o/oauth2/v2/auth"
    _TOKEN_ENDPOINT = "https://oauth2.googleapis.com/token"
    _USERINFO_ENDPOINT = "https://openidconnect.googleapis.com/v1/userinfo"

    def __init__(self) -> None:
        self._client_id = os.environ["GOOGLE_CLIENT_ID"]
        # Secret is stored in a private attribute and never referenced in logs.
        self.__client_secret = os.environ["GOOGLE_CLIENT_SECRET"]

    # ------------------------------------------------------------------

    def authorization_url(self, redirect_uri: str, state: Optional[str] = None) -> str:
        params: Dict[str, str] = {
            "client_id": self._client_id,
            "redirect_uri": redirect_uri,
            "response_type": "code",
            "scope": "openid email profile",
            "access_type": "online",
        }
        if state:
            params["state"] = state
        url = f"{self._AUTH_ENDPOINT}?{urlencode(params)}"
        logger.debug("Google: generated authorization URL (client_id=%s)", self._client_id)
        return url

    def exchange_code(self, code: str, redirect_uri: str) -> Dict[str, Any]:
        payload = {
            "code": code,
            "client_id": self._client_id,
            "client_secret": self.__client_secret,  # never logged
            "redirect_uri": redirect_uri,
            "grant_type": "authorization_code",
        }
        # Do NOT log payload – it contains the client secret.
        logger.debug("Google: exchanging authorisation code for tokens")
        token_data = self._post_json(self._TOKEN_ENDPOINT, payload)
        logger.debug("Google: token exchange successful")
        return token_data

    def get_user_profile(self, access_token: str) -> OAuthUserProfile:
        # access_token is sensitive – never log its value.
        logger.debug("Google: fetching user profile")
        data = self._get_json(
            self._USERINFO_ENDPOINT,
            params={"access_token": access_token},
        )
        profile = OAuthUserProfile(
            uid=str(data["sub"]),
            email=data.get("email", ""),
            name=data.get("name", ""),
            provider=self.PROVIDER_NAME,
        )
        logger.debug(
            "Google: profile fetched (uid=%s, email_domain=%s)",
            profile.uid,
            profile.email.split("@")[-1] if "@" in profile.email else "unknown",
        )
        return profile


# ---------------------------------------------------------------------------
# Facebook
# ---------------------------------------------------------------------------


class FacebookOAuthProvider(OAuthProvider):
    """
    OAuth2 provider implementation for Facebook (Meta).

    Required environment variables:
      FACEBOOK_CLIENT_ID     – App ID from Meta for Developers.
      FACEBOOK_CLIENT_SECRET – App secret (never logged).

    Scopes requested: email, public_profile (minimum required).
    Graph API version: v18.0
    """

    PROVIDER_NAME = "facebook"

    _AUTH_ENDPOINT = "https://www.facebook.com/v18.0/dialog/oauth"
    _TOKEN_ENDPOINT = "https://graph.facebook.com/v18.0/oauth/access_token"
    _USERINFO_ENDPOINT = "https://graph.facebook.com/v18.0/me"

    def __init__(self) -> None:
        self._client_id = os.environ["FACEBOOK_CLIENT_ID"]
        self.__client_secret = os.environ["FACEBOOK_CLIENT_SECRET"]

    # ------------------------------------------------------------------

    def authorization_url(self, redirect_uri: str, state: Optional[str] = None) -> str:
        params: Dict[str, str] = {
            "client_id": self._client_id,
            "redirect_uri": redirect_uri,
            "scope": "email,public_profile",
            "response_type": "code",
        }
        if state:
            params["state"] = state
        url = f"{self._AUTH_ENDPOINT}?{urlencode(params)}"
        logger.debug("Facebook: generated authorization URL (client_id=%s)", self._client_id)
        return url

    def exchange_code(self, code: str, redirect_uri: str) -> Dict[str, Any]:
        payload = {
            "code": code,
            "client_id": self._client_id,
            "client_secret": self.__client_secret,  # never logged
            "redirect_uri": redirect_uri,
        }
        logger.debug("Facebook: exchanging authorisation code for tokens")
        token_data = self._post_json(self._TOKEN_ENDPOINT, payload)
        logger.debug("Facebook: token exchange successful")
        return token_data

    def get_user_profile(self, access_token: str) -> OAuthUserProfile:
        # access_token is sensitive – never log its value.
        logger.debug("Facebook: fetching user profile")
        data = self._get_json(
            self._USERINFO_ENDPOINT,
            params={
                "fields": "id,name,email",
                "access_token": access_token,  # passed as query param, not logged
            },
        )
        profile = OAuthUserProfile(
            uid=str(data["id"]),
            email=data.get("email", ""),
            name=data.get("name", ""),
            provider=self.PROVIDER_NAME,
        )
        logger.debug(
            "Facebook: profile fetched (uid=%s, email_domain=%s)",
            profile.uid,
            profile.email.split("@")[-1] if "@" in profile.email else "unknown",
        )
        return profile


# ---------------------------------------------------------------------------
# Factory
# ---------------------------------------------------------------------------

# Registry maps provider name → provider class.
# To add a new provider, register it here without touching existing code.
_PROVIDER_REGISTRY: Dict[str, type] = {
    GoogleOAuthProvider.PROVIDER_NAME: GoogleOAuthProvider,
    FacebookOAuthProvider.PROVIDER_NAME: FacebookOAuthProvider,
}


class OAuthClientFactory:
    """
    Factory that returns a configured OAuthProvider instance by name.

    Usage::

        provider = OAuthClientFactory.get_provider("google")
        url = provider.authorization_url(redirect_uri=..., state=...)

    Extending with a new provider:
        1. Subclass OAuthProvider and implement the three abstract methods.
        2. Call OAuthClientFactory.register("myprovider", MyProvider).
    """

    @staticmethod
    def get_provider(provider_name: str) -> OAuthProvider:
        """
        Return an OAuthProvider instance for *provider_name*.

        Args:
            provider_name: Case-insensitive provider identifier
                           (e.g. ``"google"``, ``"facebook"``).

        Raises:
            ValueError: If the provider is not registered.
            KeyError:   If required environment variables are missing.
        """
        key = provider_name.lower()
        provider_cls = _PROVIDER_REGISTRY.get(key)
        if provider_cls is None:
            supported = ", ".join(sorted(_PROVIDER_REGISTRY))
            raise ValueError(
                f"Unknown OAuth provider '{provider_name}'. "
                f"Supported providers: {supported}"
            )
        return provider_cls()

    @staticmethod
    def register(provider_name: str, provider_cls: type) -> None:
        """
        Register a new OAuth provider class under *provider_name*.

        Args:
            provider_name: Unique string key (e.g. ``"github"``).
            provider_cls:  A class that subclasses OAuthProvider.

        Raises:
            TypeError: If *provider_cls* is not a subclass of OAuthProvider.
        """
        if not (isinstance(provider_cls, type) and issubclass(provider_cls, OAuthProvider)):
            raise TypeError(f"{provider_cls!r} must be a subclass of OAuthProvider")
        _PROVIDER_REGISTRY[provider_name.lower()] = provider_cls
        logger.info("OAuthClientFactory: registered provider '%s'", provider_name.lower())

    @staticmethod
    def supported_providers() -> list:
        """Return a sorted list of currently registered provider names."""
        return sorted(_PROVIDER_REGISTRY)
